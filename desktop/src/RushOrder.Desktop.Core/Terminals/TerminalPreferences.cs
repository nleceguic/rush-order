using System.Text.Json;
using Microsoft.Extensions.Logging;
using RushOrder.Desktop.Core.Printing;
using RushOrder.Desktop.Core.Storage;

namespace RushOrder.Desktop.Core.Terminals;

/// <summary>What this machine is set up to do, whoever signs in on it.</summary>
/// <param name="KitchenStationId">The station its kitchen screen shows; null for every dish.</param>
/// <param name="SoundVolume">From 0, silent, to 100.</param>
/// <param name="IdleMinutes">How long a shift stays open with nobody touching it; null for the app's own.</param>
/// <param name="KitchenPrinters">Null or empty when the kitchen works from the screen.</param>
/// <param name="SilentScreens">Screens, by route, where a new order makes no sound; null or empty
/// sounds on all of them, so a terminal set up before the choice existed sounds everywhere.</param>
public sealed record TerminalPreferences(
    Guid? KitchenStationId = null, int SoundVolume = 70, int? IdleMinutes = null, PrinterConfig? TicketPrinter = null,
    IReadOnlyList<KitchenPrinter>? KitchenPrinters = null, IReadOnlyList<string>? SilentScreens = null)
{
    public bool SoundsOn(string route) => SilentScreens?.Contains(route) != true;
}

/// <summary>Keeps the terminal's preferences in a file under the app data folder.</summary>
public sealed class TerminalPreferencesStore
{
    public const string FileName = "preferences.json";

    private readonly string _path;
    private readonly ILogger<TerminalPreferencesStore> _logger;

    public TerminalPreferences Current { get; private set; }

    public event Action? Changed;

    public TerminalPreferencesStore(AppDataPaths paths, ILogger<TerminalPreferencesStore> logger)
    {
        _path = Path.Combine(paths.Root, FileName);
        _logger = logger;
        Current = Load();
    }

    /// <returns>Whether the file could be written; when it could not, the change still applies
    /// until the app is closed.</returns>
    public bool Save(TerminalPreferences preferences)
    {
        if (preferences == Current) return true;
        Current = preferences;
        Changed?.Invoke();
        try
        {
            // Written next to the target and moved over it, so a crash never leaves half a file.
            var temp = _path + ".tmp";
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(preferences));
            File.Move(temp, _path, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "The terminal preferences could not be saved to {Path}", _path);
            return false;
        }
    }

    private TerminalPreferences Load()
    {
        if (!File.Exists(_path)) return new TerminalPreferences();
        try
        {
            var stored = JsonSerializer.Deserialize<TerminalPreferences>(File.ReadAllBytes(_path)) ?? new TerminalPreferences();
            return stored with
            {
                SoundVolume = Math.Clamp(stored.SoundVolume, 0, 100),
                IdleMinutes = stored.IdleMinutes is > 0 ? stored.IdleMinutes : null,
            };
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "The terminal preferences at {Path} could not be read", _path);
            return new TerminalPreferences();
        }
    }
}
