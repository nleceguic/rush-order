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

/// <summary>Keeps the terminal credential in a file under the app data folder. On Windows the
/// file is encrypted with DPAPI for the current Windows user, so copying it to another account
/// or machine is useless. Elsewhere there is no system-wide equivalent that works without a
/// desktop keyring, so the file is created readable and writable by the owner only (0600).</summary>
public sealed class TerminalCredentialStore : ITerminalCredentialStore
{
    public const string FileName = "terminal.dat";

    // Ties the DPAPI blob to this purpose: another app of the same user calling Unprotect on
    // the file without it gets nothing.
    private static readonly byte[] Entropy = "RushOrder.Desktop.TerminalCredential.v1"u8.ToArray();

    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    private readonly string _path;
    private readonly ILogger<TerminalCredentialStore> _logger;

    public TerminalCredentialStore(AppDataPaths paths, ILogger<TerminalCredentialStore> logger)
    {
        _path = Path.Combine(paths.Root, FileName);
        _logger = logger;
    }

    public TerminalCredential? Load()
    {
        if (!File.Exists(_path)) return null;
        try
        {
            var json = Unprotect(File.ReadAllBytes(_path));
            var credential = JsonSerializer.Deserialize<TerminalCredential>(json);
            return credential is { Token.Length: > 0 } ? credential : null;
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException or IOException)
        {
            // Treated as unpaired: the terminal is paired again rather than left unusable.
            _logger.LogWarning(ex, "The terminal credential at {Path} could not be read", _path);
            return null;
        }
    }

    public void Save(TerminalCredential credential)
    {
        var bytes = Protect(JsonSerializer.SerializeToUtf8Bytes(credential));

        // Written next to the target and moved over it, so a crash never leaves half a file.
        var temp = _path + ".tmp";
        File.Delete(temp);
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = OwnerOnly;
        using (var stream = new FileStream(temp, options)) stream.Write(bytes);
        File.Move(temp, _path, overwrite: true);
    }

    public void Clear() => File.Delete(_path);

    private static byte[] Protect(byte[] data) =>
        OperatingSystem.IsWindows() ? ProtectedData.Protect(data, Entropy, DataProtectionScope.CurrentUser) : data;

    private static byte[] Unprotect(byte[] data) =>
        OperatingSystem.IsWindows() ? ProtectedData.Unprotect(data, Entropy, DataProtectionScope.CurrentUser) : data;
}
