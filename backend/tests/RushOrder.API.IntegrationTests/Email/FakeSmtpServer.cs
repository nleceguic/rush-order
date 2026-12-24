using System.Collections.Concurrent;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using MimeKit;
using RushOrder.Infrastructure.Settings;

namespace RushOrder.API.IntegrationTests.Email;

/// <summary>A mail server on a local port that keeps what it receives, speaking in the clear, with
/// TLS from the start or with STARTTLS, with a certificate of its own.</summary>
internal sealed class FakeSmtpServer : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly SmtpSecurity _security;
    private readonly X509Certificate2 _certificate = CreateCertificate();
    private readonly Task _accepting;

    public FakeSmtpServer(SmtpSecurity security)
    {
        _security = security;
        _listener.Start();
        _accepting = AcceptAsync();
    }

    public ConcurrentQueue<MimeMessage> Messages { get; } = new();

    /// <summary>Each command received, and whether the connection was encrypted at that point.</summary>
    public ConcurrentQueue<(string Command, bool Encrypted)> Commands { get; } = new();

    public string Thumbprint => _certificate.Thumbprint;

    public SmtpSettings Settings() => new()
    {
        Host     = "localhost",
        Port     = ((IPEndPoint)_listener.LocalEndpoint).Port,
        Security = _security,
        SupportAddress = SupportAddress,
    };

    public const string SupportAddress = "soporte@example.org";

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        // The loop first: stopping the port under it would make its next accept throw.
        await _accepting;
        _listener.Stop();
        _certificate.Dispose();
        _stop.Dispose();
    }

    private async Task AcceptAsync()
    {
        try
        {
            while (true)
            {
                using var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                try
                {
                    await ServeAsync(client.GetStream());
                }
                catch (Exception ex) when (ex is IOException or System.Security.Authentication.AuthenticationException)
                {
                    // The client hung up, as it does when it does not trust the certificate.
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Disposed.
        }
    }

    private async Task ServeAsync(Stream stream)
    {
        var encrypted = _security == SmtpSecurity.Tls;
        if (encrypted) stream = await EncryptAsync(stream);
        await SendAsync(stream, "220 fake ready");

        while (await ReadLineAsync(stream) is { } line)
        {
            Commands.Enqueue((line, encrypted));
            switch (line.Split(' ')[0].ToUpperInvariant())
            {
                case "EHLO":
                    await SendAsync(stream, _security == SmtpSecurity.StartTls && !encrypted
                        ? "250-fake\r\n250 STARTTLS"
                        : "250-fake\r\n250 AUTH PLAIN");
                    break;
                case "STARTTLS":
                    await SendAsync(stream, "220 go ahead");
                    stream = await EncryptAsync(stream);
                    encrypted = true;
                    break;
                case "AUTH":
                    await SendAsync(stream, "235 welcome");
                    break;
                case "DATA":
                    await SendAsync(stream, "354 go ahead");
                    Messages.Enqueue(await ReadMessageAsync(stream));
                    await SendAsync(stream, "250 queued");
                    break;
                case "QUIT":
                    await SendAsync(stream, "221 bye");
                    return;
                default:
                    await SendAsync(stream, "250 ok");
                    break;
            }
        }
    }

    private async Task<Stream> EncryptAsync(Stream stream)
    {
        var tls = new SslStream(stream);
        await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = _certificate }, _stop.Token);
        return tls;
    }

    private async Task<MimeMessage> ReadMessageAsync(Stream stream)
    {
        var text = new StringBuilder();
        while (await ReadLineAsync(stream) is { } line && line != ".")
            text.Append(line.StartsWith('.') ? line[1..] : line).Append("\r\n");
        return await MimeMessage.LoadAsync(new MemoryStream(Encoding.Latin1.GetBytes(text.ToString())));
    }

    // Byte by byte: a buffered reader could swallow the start of the TLS handshake.
    private async Task<string?> ReadLineAsync(Stream stream)
    {
        var line = new List<byte>();
        var next = new byte[1];
        while (await stream.ReadAsync(next, _stop.Token) == 1)
        {
            if (next[0] == '\n') return Encoding.Latin1.GetString(line.ToArray()).TrimEnd('\r');
            line.Add(next[0]);
        }
        return null;
    }

    private async Task SendAsync(Stream stream, string reply) =>
        await stream.WriteAsync(Encoding.ASCII.GetBytes(reply + "\r\n"), _stop.Token);

    private static X509Certificate2 CreateCertificate()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        // Windows only serves TLS with a key that has been through a PFX.
        return X509CertificateLoader.LoadPkcs12(certificate.Export(X509ContentType.Pfx), null);
    }
}
