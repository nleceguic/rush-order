using Microsoft.Extensions.Options;
using Velopack;
using Velopack.Sources;

namespace RushOrder.Desktop.Avalonia.Updates;

internal sealed class VelopackUpdater : IAppUpdater
{
    private readonly UpdateOptions _options;
    private UpdateManager? _manager;
    private VelopackAsset? _downloaded;

    public VelopackUpdater(IOptions<UpdateOptions> options) => _options = options.Value;

    public async Task<string?> FetchAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_options.Source)) return null;

        _manager ??= CreateManager(_options.Source);
        // A copy that was built from source, or unzipped, has no updater next to it.
        if (!_manager.IsInstalled) return null;

        var update = await _manager.CheckForUpdatesAsync();
        if (update is null) return null;
        await _manager.DownloadUpdatesAsync(update, cancelToken: ct);
        _downloaded = update.TargetFullRelease;
        return _downloaded.Version.ToString();
    }

    public void InstallWhenClosed() =>
        // The arguments may hold configuration, so the new version starts with them too.
        _manager!.WaitExitThenApplyUpdates(_downloaded, restartArgs: Environment.GetCommandLineArgs()[1..]);

    private static UpdateManager CreateManager(string source) =>
        Uri.TryCreate(source, UriKind.Absolute, out var url) && url.Host == "github.com"
            ? new UpdateManager(new GithubSource(source, accessToken: null, prerelease: false))
            : new UpdateManager(source);
}
