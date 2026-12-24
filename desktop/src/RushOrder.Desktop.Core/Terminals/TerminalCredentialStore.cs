using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using RushOrder.Desktop.Core.Storage;

namespace RushOrder.Desktop.Core.Terminals;

/// <summary>What a paired terminal keeps between runs. The names are copied at pairing so the
/// sign-in screen can show them before anyone has signed in.</summary>
public sealed record TerminalCredential(
    string Token,
    Guid TerminalId,
    string TerminalName,
    Guid RestaurantId,
    string RestaurantName);

public interface ITerminalCredentialStore
{
    /// <summary>The stored credential, or null when the terminal is not paired or the file cannot be read.</summary>
    TerminalCredential? Load();

    void Save(TerminalCredential credential);

    void Clear();
}

/// <summary>Keeps the terminal credential in a <see cref="ProtectedFile"/> under the app data folder.</summary>
public sealed class TerminalCredentialStore : ITerminalCredentialStore
{
    public const string FileName = "terminal.dat";

    private readonly ProtectedFile _file;
    private readonly ILogger<TerminalCredentialStore> _logger;

    public TerminalCredentialStore(AppDataPaths paths, ILogger<TerminalCredentialStore> logger)
    {
        _file = new ProtectedFile(Path.Combine(paths.Root, FileName), "RushOrder.Desktop.TerminalCredential.v1");
        _logger = logger;
    }

    public TerminalCredential? Load()
    {
        if (!_file.Exists) return null;
        try
        {
            var credential = JsonSerializer.Deserialize<TerminalCredential>(_file.Read());
            return credential is { Token.Length: > 0 } ? credential : null;
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException or IOException)
        {
            // Treated as unpaired: the terminal is paired again rather than left unusable.
            _logger.LogWarning(ex, "The terminal credential at {Path} could not be read", _file.Path);
            return null;
        }
    }

    public void Save(TerminalCredential credential) => _file.Write(JsonSerializer.SerializeToUtf8Bytes(credential));

    public void Clear() => _file.Delete();
}
