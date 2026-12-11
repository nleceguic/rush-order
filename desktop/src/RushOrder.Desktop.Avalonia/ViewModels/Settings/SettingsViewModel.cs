using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RushOrder.Desktop.Avalonia.Audio;
using RushOrder.Desktop.Avalonia.ViewModels.Orders;
using RushOrder.Desktop.Core.Kitchen;
using RushOrder.Desktop.Core.Menu;
using RushOrder.Desktop.Core.Session;
using RushOrder.Desktop.Core.Terminals;

namespace RushOrder.Desktop.Avalonia.ViewModels.Settings;

/// <summary>A station the terminal's kitchen screen can show; null is every dish.</summary>
public sealed record StationChoice(Guid? Id, string Name);

/// <summary>Ajustes: what this terminal's kitchen screen shows and how loud it is, applied at once,
/// and the stations and waiting times the whole restaurant shares, applied on saving.</summary>
public sealed partial class SettingsViewModel : WidgetViewModelBase
{
    private static readonly StationChoice AllStations = new(null, "Todas las partidas");

    private readonly KitchenApiClient _kitchen;
    private readonly MenuApiClient _menu;
    private readonly SessionState _session;
    private readonly TerminalPreferencesStore _preferences;
    private readonly INotificationSound _sound;
    private IReadOnlyList<CategoryDto> _categories = [];

    // Filling the form is not the person choosing something.
    private bool _filling;

    [ObservableProperty] private decimal? _warnAfterMinutes;
    [ObservableProperty] private decimal? _lateAfterMinutes;
    [ObservableProperty] private StationChoice? _selectedStation;
    [ObservableProperty] private double _volume;
    [ObservableProperty] private string? _terminalError;
    [ObservableProperty] private string? _formError;
    [ObservableProperty] private string? _savedMessage;
    [ObservableProperty] private string? _unassignedMessage;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private bool _isSaving;

    public ObservableCollection<StationChoice> StationChoices { get; } = [];
    public ObservableCollection<StationEditViewModel> Stations { get; } = [];

    public SettingsViewModel(
        KitchenApiClient kitchen, MenuApiClient menu, SessionState session,
        TerminalPreferencesStore preferences, INotificationSound sound)
    {
        _kitchen = kitchen;
        _menu = menu;
        _session = session;
        _preferences = preferences;
        _sound = sound;
        _volume = preferences.Current.SoundVolume;
        _ = RefreshAsync();
    }

    protected override async Task LoadAsync()
    {
        if (_session.CurrentRestaurant?.Id is not { } restaurantId) return;
        BeginLoad();

        var settings = await _kitchen.GetSettingsAsync(restaurantId);
        var categories = await _menu.GetCategoriesAsync(restaurantId);
        if ((settings.Error ?? categories.Error) is { } error)
        {
            ShowFailure(error);
            return;
        }

        _categories = categories.Value!;
        Fill(settings.Value!);
        ShowReady();
    }

    private void Fill(KitchenSettingsDto settings)
    {
        _filling = true;
        WarnAfterMinutes = settings.WarnAfterMinutes;
        LateAfterMinutes = settings.LateAfterMinutes;

        Stations.Clear();
        foreach (var station in settings.Stations) Stations.Add(Edit(station.Id, station.Name, station.CategoryIds));

        StationChoices.Clear();
        StationChoices.Add(AllStations);
        foreach (var station in settings.Stations) StationChoices.Add(new StationChoice(station.Id, station.Name));
        SelectedStation = StationChoices.FirstOrDefault(s => s.Id == _preferences.Current.KitchenStationId) ?? AllStations;
        _filling = false;

        CheckUnassigned();
    }

    private StationEditViewModel Edit(Guid? id, string name, IReadOnlyCollection<Guid> categoryIds) => new(
        id, name,
        [.. _categories.Select(c => new CategoryChoiceViewModel(c.Id, c.Name, categoryIds.Contains(c.Id), OnEdited))],
        OnEdited);

    private void OnEdited()
    {
        SavedMessage = null;
        CheckUnassigned();
    }

    /// <summary>A category no station has is only seen on a screen that shows them all.</summary>
    private void CheckUnassigned()
    {
        var assigned = Stations.SelectMany(s => s.CategoryIds).ToHashSet();
        var missing = _categories.Where(c => !assigned.Contains(c.Id)).Select(c => c.Name).ToList();
        UnassignedMessage = Stations.Count == 0 || missing.Count == 0
            ? null
            : $"Sin partida: {string.Join(", ", missing)}. Solo se ven en un terminal con todas las partidas.";
    }

    // ── This terminal ────────────────────────────────────────────────────────

    partial void OnSelectedStationChanged(StationChoice? value)
    {
        // The combo box clears its selection while its items load.
        if (!_filling && value is not null) SavePreferences(_preferences.Current with { KitchenStationId = value.Id });
    }

    partial void OnVolumeChanged(double value) =>
        SavePreferences(_preferences.Current with { SoundVolume = (int)Math.Round(value) });

    private void SavePreferences(TerminalPreferences preferences) =>
        TerminalError = _preferences.Save(preferences)
            ? null
            : "No se ha podido guardar en este equipo. El cambio se perderá al cerrar la aplicación.";

    [RelayCommand]
    private void TestSound() => _sound.PlayNewOrder(_preferences.Current.SoundVolume);

    // ── The restaurant ───────────────────────────────────────────────────────

    partial void OnWarnAfterMinutesChanged(decimal? value) => SavedMessage = null;

    partial void OnLateAfterMinutesChanged(decimal? value) => SavedMessage = null;

    [RelayCommand]
    private void AddStation()
    {
        Stations.Add(Edit(null, "", []));
        OnEdited();
    }

    [RelayCommand]
    private void RemoveStation(StationEditViewModel station)
    {
        Stations.Remove(station);
        OnEdited();
    }

    private bool CanSave => !IsSaving;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task Save()
    {
        SavedMessage = null;
        FormError = Problem();
        if (FormError is not null || _session.CurrentRestaurant?.Id is not { } restaurantId) return;

        IsSaving = true;
        var result = await _kitchen.SaveSettingsAsync(
            restaurantId, (int)WarnAfterMinutes!, (int)LateAfterMinutes!,
            [.. Stations.Select(s => new KitchenStationInput(s.Id, s.Name.Trim(), s.CategoryIds))]);
        IsSaving = false;

        if (result.Error is { } error)
        {
            FormError = OrderFormat.Explain(error);
            return;
        }
        Fill(result.Value!);
        SavedMessage = "Cambios guardados.";
    }

    private string? Problem()
    {
        if (WarnAfterMinutes is null || LateAfterMinutes is null) return "Escribe los minutos de los dos avisos.";
        if (LateAfterMinutes <= WarnAfterMinutes) return "El aviso rojo tiene que llegar después del amarillo.";
        if (Stations.Any(s => string.IsNullOrWhiteSpace(s.Name))) return "Pon un nombre a cada partida.";
        return Stations.GroupBy(s => s.Name.Trim(), StringComparer.CurrentCultureIgnoreCase).Any(g => g.Count() > 1)
            ? "Hay dos partidas con el mismo nombre."
            : null;
    }
}
