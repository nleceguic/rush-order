using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RushOrder.Desktop.Avalonia.Audio;
using RushOrder.Desktop.Avalonia.Updates;
using RushOrder.Desktop.Avalonia.ViewModels;
using RushOrder.Desktop.Avalonia.ViewModels.Kitchen;
using RushOrder.Desktop.Avalonia.ViewModels.Settings;
using RushOrder.Desktop.Avalonia.ViewModels.Shell;
using RushOrder.Desktop.Core.Kitchen;
using RushOrder.Desktop.Core.Menu;
using RushOrder.Desktop.Core.Restaurants;
using RushOrder.Desktop.Core.Storage;
using RushOrder.Desktop.Core.Terminals;

namespace RushOrder.Desktop.Avalonia.Tests.Support;

public sealed class RecordedSound : INotificationSound
{
    public List<int> Volumes { get; } = [];
    public void PlayNewOrder(int volume) => Volumes.Add(volume);
}

/// <summary>The kitchen and settings screens of a restaurant with two stations, Caliente and Fría,
/// and a category, Bebidas, that neither cooks.</summary>
public sealed class KitchenHarness : IDisposable
{
    public static readonly Guid Hot = Guid.Parse("50000000-0000-0000-0000-000000000001");
    public static readonly Guid Cold = Guid.Parse("50000000-0000-0000-0000-000000000002");
    public static readonly Guid Mains = Guid.Parse("60000000-0000-0000-0000-000000000001");
    public static readonly Guid Starters = Guid.Parse("60000000-0000-0000-0000-000000000002");
    public static readonly Guid Drinks = Guid.Parse("60000000-0000-0000-0000-000000000003");

    public static readonly string DisplayPath = $"api/v1/restaurants/{TestServices.RestaurantId}/kitchen";
    public static readonly string SettingsPath = DisplayPath + "/settings";

    private readonly string _dataDir = Path.Combine(Path.GetTempPath(), "rushorder-tests", Guid.NewGuid().ToString("N"));
    private readonly List<IDisposable> _screens = [];

    public TestServices Services { get; } = new TestServices().SignedInAs("Kitchen");
    public StubApi Api => Services.Api;
    public StruckDishes Struck { get; } = new();
    public RecordedSound Sound { get; } = new();
    public InMemoryCredentialStore Credentials { get; } = new() { Stored = DemoTerminal.Credential };
    public FakeUpdater Updater { get; } = new();
    public UpdateService Updates { get; }
    public TerminalPreferencesStore Preferences { get; }

    public static object Settings(int warn = 10, int late = 18) => new
    {
        warnAfterMinutes = warn, lateAfterMinutes = late,
        stations = new[]
        {
            new { id = Hot, name = "Caliente", categoryIds = new[] { Mains } },
            new { id = Cold, name = "Fría", categoryIds = new[] { Starters } },
        },
    };

    public static object Line(string name, Guid? categoryId, int quantity = 1, string? notes = null, Guid? id = null) => new
    {
        id = id ?? Guid.NewGuid(), name, quantity, notes, modifiers = Array.Empty<string>(), categoryId,
    };

    public static object Ticket(Guid id, int minutesAgo = 2, string status = "Pending", string? notes = null, params object[] lines) => new
    {
        id, orderNumber = "#2026-0846", tableName = "Mesa 12", status, source = "Manual", notes,
        placedAt = TestServices.Now.AddMinutes(-minutesAgo),
        lines = lines.Length > 0 ? lines : [Line("Entrecot", Mains, 2)],
    };

    public static object Recallable(Guid orderId, int secondsLeft = 90, Guid? categoryId = null) => new
    {
        orderId, orderNumber = "#2026-0846", tableName = "Mesa 12", secondsLeft, categoryIds = new[] { categoryId ?? Mains },
    };

    public KitchenHarness()
    {
        Preferences = NewPreferences();
        Updates = new UpdateService(Updater, new FakeLifetime(), Services.Time, Options.Create(new UpdateOptions()),
            NullLogger<UpdateService>.Instance);
        Show();
        Api.OnData(SettingsPath, Settings());
        Api.OnData("api/v1/menu/categories", new[]
        {
            Category(Mains, "Principales"), Category(Starters, "Entrantes"), Category(Drinks, "Bebidas"),
        });
    }

    /// <summary>The preferences as the next run of the app would read them.</summary>
    public TerminalPreferencesStore NewPreferences() =>
        new(new AppDataPaths(_dataDir), NullLogger<TerminalPreferencesStore>.Instance);

    public void Show(params object[] tickets) => Show(tickets, []);

    public void Show(object[] tickets, object[] recallable) =>
        Api.OnData(DisplayPath, new { settings = Settings(), averageSecondsToday = 860, tickets, recallable });

    public async Task<KitchenViewModel> KitchenAsync()
    {
        Services.Navigation.NavigateTo(Routes.Kitchen);
        var kitchen = new KitchenViewModel(
            new KitchenApiClient(Api.CreateClient(), NullLogger<KitchenApiClient>.Instance),
            Services.Gateway(), Services.Session, Services.Realtime(), Preferences, Struck, Sound, Services.Navigation, Services.Time,
            Updates);
        _screens.Add(kitchen);
        await Eventually.UntilAsync(() => kitchen.State != WidgetLoadState.Loading);
        return kitchen;
    }

    public async Task<SettingsViewModel> SettingsAsync()
    {
        var settings = new SettingsViewModel(
            new KitchenApiClient(Api.CreateClient(), NullLogger<KitchenApiClient>.Instance),
            new MenuApiClient(Api.CreateClient(), NullLogger<MenuApiClient>.Instance),
            Services.Session, Preferences,
            new TerminalSettingsViewModel(
                new TerminalAdminApiClient(Api.CreateClient(), NullLogger<TerminalAdminApiClient>.Instance), Credentials, Preferences,
                Services.Queue, Services.Session, Sound, Options.Create(new ShiftOptions())),
            new PrinterSettingsViewModel(Services.Printer(Preferences), Preferences, Credentials),
            new FiscalSettingsViewModel(
                new RestaurantApiClient(Api.CreateClient(), NullLogger<RestaurantApiClient>.Instance), Services.Session));
        await Eventually.UntilAsync(() => settings.State != WidgetLoadState.Loading);
        return settings;
    }

    private static object Category(Guid id, string name) => new
    {
        id, restaurantId = TestServices.RestaurantId, name, description = (string?)null, imageUrl = (string?)null, sortOrder = 0,
    };

    public void Dispose()
    {
        foreach (var screen in _screens) screen.Dispose();
        if (Directory.Exists(_dataDir)) Directory.Delete(_dataDir, recursive: true);
    }
}
