namespace RushOrder.Desktop.Core.Storage;

/// <summary>The per-user folder the app writes to: %LOCALAPPDATA%\RushOrder on Windows,
/// $XDG_DATA_HOME/RushOrder (usually ~/.local/share/RushOrder) on Linux.</summary>
public sealed class AppDataPaths
{
    public const string DataDirectoryKey = "DataDirectory";
    private const string AppFolderName = "RushOrder";

    public string Root { get; }
    public string Logs => Path.Combine(Root, "logs");

    public AppDataPaths(string root)
    {
        Root = root;
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(Logs);
    }

    /// <summary>Uses <paramref name="overrideRoot"/> when configured; otherwise the platform's
    /// local application data folder. A bare container may have no HOME, in which case .NET
    /// returns an empty path, so the temp folder is the last resort.</summary>
    public static AppDataPaths Create(string? overrideRoot)
    {
        if (!string.IsNullOrWhiteSpace(overrideRoot))
            return new AppDataPaths(Path.GetFullPath(overrideRoot));

        var localData = Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create);
        var baseDir = string.IsNullOrEmpty(localData) ? Path.GetTempPath() : localData;
        return new AppDataPaths(Path.Combine(baseDir, AppFolderName));
    }
}
