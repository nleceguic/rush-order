using System.Security.Cryptography;

namespace RushOrder.Desktop.Core.Storage;

/// <summary>A small file under the app data folder that only this Windows user can read: on
/// Windows it is encrypted with DPAPI for the current user, so copying it to another account or
/// machine is useless. Elsewhere there is no system-wide equivalent that works without a desktop
/// keyring, so it is created readable and writable by the owner only (0600).</summary>
internal sealed class ProtectedFile
{
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    private readonly byte[] _entropy;

    public string Path { get; }

    /// <param name="purpose">Ties the DPAPI blob to one use: another app of the same user calling
    /// Unprotect on the file without it gets nothing.</param>
    public ProtectedFile(string path, string purpose)
    {
        Path = path;
        _entropy = System.Text.Encoding.UTF8.GetBytes(purpose);
    }

    public bool Exists => File.Exists(Path);

    /// <exception cref="CryptographicException">The file was written by another user or machine.</exception>
    public byte[] Read()
    {
        var data = File.ReadAllBytes(Path);
        return OperatingSystem.IsWindows() ? ProtectedData.Unprotect(data, _entropy, DataProtectionScope.CurrentUser) : data;
    }

    public void Write(byte[] data)
    {
        var bytes = OperatingSystem.IsWindows() ? ProtectedData.Protect(data, _entropy, DataProtectionScope.CurrentUser) : data;

        // Written next to the target and moved over it, so a crash never leaves half a file.
        var temp = Path + ".tmp";
        File.Delete(temp);
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = OwnerOnly;
        using (var stream = new FileStream(temp, options)) stream.Write(bytes);
        File.Move(temp, Path, overwrite: true);
    }

    public void Delete() => File.Delete(Path);
}
