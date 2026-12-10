using Microsoft.Extensions.Logging.Abstractions;
using RushOrder.Desktop.Core.Storage;
using RushOrder.Desktop.Core.Terminals;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.Core;

public sealed class TerminalCredentialStoreTests : IDisposable
{
    private static readonly TerminalCredential Credential =
        new("secret-terminal-token", Guid.NewGuid(), "Sala 1", Guid.NewGuid(), "El Rincón del Chef");

    private readonly string _dataDir = Path.Combine(Path.GetTempPath(), "rushorder-tests", Guid.NewGuid().ToString("N"));
    private readonly TerminalCredentialStore _store;

    public TerminalCredentialStoreTests() =>
        _store = new TerminalCredentialStore(new AppDataPaths(_dataDir), NullLogger<TerminalCredentialStore>.Instance);

    private string FilePath => Path.Combine(_dataDir, TerminalCredentialStore.FileName);

    [Fact]
    public void Nothing_is_stored_on_a_new_terminal() => Assert.Null(_store.Load());

    [Fact]
    public void A_saved_credential_reads_back()
    {
        _store.Save(Credential);

        Assert.Equal(Credential, _store.Load());
    }

    [Fact]
    public void The_token_is_never_written_in_clear_on_Windows()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "DPAPI is Windows only.");
        _store.Save(Credential);

        var bytes = File.ReadAllBytes(FilePath);
        Assert.DoesNotContain("secret-terminal-token", System.Text.Encoding.UTF8.GetString(bytes));
    }

    [Fact]
    public void Only_the_owner_can_read_the_file_elsewhere()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix permissions only.");
        _store.Save(Credential);

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(FilePath));
    }

    [Fact]
    public void A_damaged_file_counts_as_not_paired()
    {
        File.WriteAllBytes(FilePath, [1, 2, 3, 4]);

        Assert.Null(_store.Load());
    }

    [Fact]
    public void Clear_forgets_the_terminal()
    {
        _store.Save(Credential);

        _store.Clear();

        Assert.Null(_store.Load());
        Assert.False(File.Exists(FilePath));
    }

    public void Dispose()
    {
        if (Directory.Exists(_dataDir)) Directory.Delete(_dataDir, recursive: true);
    }
}
