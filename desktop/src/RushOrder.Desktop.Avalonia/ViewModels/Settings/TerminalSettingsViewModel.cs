using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Options;
using RushOrder.Desktop.Avalonia.Audio;
using RushOrder.Desktop.Avalonia.ViewModels.Orders;
using RushOrder.Desktop.Avalonia.ViewModels.Shell;
using RushOrder.Desktop.Core.Offline;
using RushOrder.Desktop.Core.Session;
using RushOrder.Desktop.Core.Terminals;

namespace RushOrder.Desktop.Avalonia.ViewModels.Settings;

public sealed record IdleChoice(int Minutes)
{
    public string Label => Minutes % 60 == 0 ? (Minutes == 60 ? "1 hora" : $"{Minutes / 60} horas") : $"{Minutes} minutos";
    public override string ToString() => Label;
}

/// <summary>A screen, and whether a new order sounds on this terminal while it is open.</summary>
public sealed partial class SoundScreenOption : ObservableObject
{
    public string Route { get; }
    public string Label { get; }

    [ObservableProperty] private bool _isOn;

    public SoundScreenOption(string route, string label, bool isOn)
    {
        Route = route;
        Label = label;
        _isOn = isOn;
    }
}

/// <summary>This machine: its name and pairing, its sound and when it closes a forgotten shift.</summary>
public sealed partial class TerminalSettingsViewModel : ObservableObject
{
    private static readonly int[] UsualMinutes = [5, 10, 15, 30, 60, 120];

    private readonly TerminalAdminApiClient _terminals;
    private readonly ITerminalCredentialStore _store;
    private readonly TerminalPreferencesStore _preferences;
    private readonly OfflineQueue _queue;
    private readonly SessionState _session;
    private readonly INotificationSound _sound;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RenameCommand))]
    private string _name;

    [ObservableProperty] private string? _message;
    [ObservableProperty] private string? _error;
    [ObservableProperty] private IdleChoice? _selectedIdle;
    [ObservableProperty] private double _volume;
    [ObservableProperty] private bool _isRevoking;
    [ObservableProperty] private string _revokeWarning = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RenameCommand), nameof(ConfirmRevokeCommand))]
    private bool _isBusy;

    public IReadOnlyList<IdleChoice> IdleChoices { get; }
    public IReadOnlyList<SoundScreenOption> SoundScreens { get; }

    public string Version { get; } =
        $"Rush Order {Assembly.GetExecutingAssembly().GetName().Version?.ToString(3)}";

    public TerminalSettingsViewModel(
        TerminalAdminApiClient terminals, ITerminalCredentialStore store, TerminalPreferencesStore preferences,
        OfflineQueue queue, SessionState session, INotificationSound sound, IOptions<ShiftOptions> shift)
    {
        _terminals = terminals;
        _store = store;
        _preferences = preferences;
        _queue = queue;
        _session = session;
        _sound = sound;
        _name = store.Load()?.TerminalName ?? "";
        _volume = preferences.Current.SoundVolume;

        var idle = preferences.Current.IdleMinutes ?? Math.Max(1, (int)shift.Value.IdleTimeout.TotalMinutes);
        IdleChoices = [.. UsualMinutes.Append(idle).Distinct().Order().Select(m => new IdleChoice(m))];
        _selectedIdle = IdleChoices.First(c => c.Minutes == idle);

        SoundScreens = [.. Routes.All.Select(d => new SoundScreenOption(d.RouteKey, d.Label, preferences.Current.SoundsOn(d.RouteKey)))];
        foreach (var screen in SoundScreens) screen.PropertyChanged += (_, _) => SaveSoundScreens();
    }

    private void SaveSoundScreens() =>
        Save(_preferences.Current with { SilentScreens = [.. SoundScreens.Where(s => !s.IsOn).Select(s => s.Route)] });

    partial void OnSelectedIdleChanged(IdleChoice? value)
    {
        // The combo box clears its selection while its items load.
        if (value is not null) Save(_preferences.Current with { IdleMinutes = value.Minutes });
    }

    partial void OnVolumeChanged(double value) => Save(_preferences.Current with { SoundVolume = (int)Math.Round(value) });

    private void Save(TerminalPreferences preferences) =>
        Error = _preferences.Save(preferences) ? null : PreferencesNotSaved;

    public const string PreferencesNotSaved = "No se ha podido guardar en este equipo. El cambio se perderá al cerrar la aplicación.";

    [RelayCommand]
    private void TestSound() => _sound.PlayNewOrder(_preferences.Current.SoundVolume);

    partial void OnNameChanged(string value) => Message = null;

    private bool CanRename() => !IsBusy && !string.IsNullOrWhiteSpace(Name) && Name.Trim() != _store.Load()?.TerminalName;

    [RelayCommand(CanExecute = nameof(CanRename))]
    private async Task Rename()
    {
        if (_store.Load() is not { } credential) return;
        IsBusy = true;
        Message = Error = null;
        var result = await _terminals.RenameAsync(credential.TerminalId, Name.Trim());
        if (result.Error is { } error)
        {
            Error = OrderFormat.Explain(error);
        }
        else
        {
            _store.Save(credential with { TerminalName = result.Value!.Name });
            Name = result.Value.Name;
            Message = "Nombre guardado.";
        }
        IsBusy = false;
    }

    [RelayCommand]
    private void StartRevoke()
    {
        var pending = _queue.Pending.Count;
        RevokeWarning = "Se cerrará el turno y habrá que emparejar este equipo otra vez para usarlo."
            + (pending == 0 ? "" : $" Hay {ConnectivityStatusViewModel.Changes(pending)} sin enviar: solo se enviarán si lo emparejas con este mismo restaurante.");
        IsRevoking = true;
    }

    [RelayCommand]
    private void KeepPairing() => IsRevoking = false;

    private bool IsIdle() => !IsBusy;

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task ConfirmRevoke()
    {
        if (_store.Load() is not { } credential) return;
        IsBusy = true;
        Error = null;
        var result = await _terminals.RevokeAsync(credential.TerminalId);
        IsBusy = false;
        if (result.Error is { } error)
        {
            Error = OrderFormat.Explain(error);
            IsRevoking = false;
            return;
        }
        // With no credential left, the end of the shift leads to pairing.
        _store.Clear();
        _session.SignOut();
    }
}
