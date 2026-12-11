namespace RushOrder.Desktop.Avalonia.Updates;

public interface IAppUpdater
{
    /// <summary>Downloads the newest version and returns its number, or null when this one is the newest.</summary>
    Task<string?> FetchAsync(CancellationToken ct);

    /// <summary>Leaves the updater waiting for the app to close, to install what was downloaded
    /// and open it again.</summary>
    void InstallWhenClosed();
}
