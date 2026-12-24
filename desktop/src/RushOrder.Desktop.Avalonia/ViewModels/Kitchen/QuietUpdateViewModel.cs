using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RushOrder.Desktop.Avalonia.Updates;

namespace RushOrder.Desktop.Avalonia.ViewModels.Kitchen;

/// <summary>Installs a downloaded update on a kitchen screen, whose shift never ends for
/// inactivity. Only after <see cref="QuietFor"/> without a ticket, and after a visible countdown
/// of <see cref="Warning"/> that any ticket cancels; the shift is reopened once the app is back.</summary>
public sealed partial class QuietUpdateViewModel : ObservableObject
{
    public static readonly TimeSpan QuietFor = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan Warning = TimeSpan.FromSeconds(60);

    private readonly UpdateService _updates;
    private DateTimeOffset? _quietSince;
    private DateTimeOffset? _installAt;
    private DateTimeOffset _lastTick;

    /// <summary>The countdown the kitchen sees before the restart; null when none is running.</summary>
    [ObservableProperty] private string? _notice;

    public QuietUpdateViewModel(UpdateService updates) => _updates = updates;

    /// <param name="isQuiet">The screen shows no ticket, has nothing waiting to be sent and is up to date.</param>
    public void Tick(DateTimeOffset now, bool isQuiet)
    {
        _lastTick = now;
        if (!isQuiet || !_updates.IsReady)
        {
            Reset(null);
            return;
        }

        _quietSince ??= now;
        if (_installAt is null)
        {
            if (now - _quietSince < QuietFor) return;
            _installAt = now + Warning;
        }

        var left = _installAt.Value - now;
        if (left > TimeSpan.Zero)
        {
            Notice = $"Hay una versión nueva. Se instalará en {Math.Ceiling(left.TotalSeconds):0} s y esta pantalla volverá sola. Si entra un pedido, se espera.";
            return;
        }

        // Should installing fail, the app stays open and tries again after another quiet spell.
        Reset(now);
        _updates.RequestInstallDuringShift();
    }

    /// <summary>The kitchen expects orders soon: another full quiet spell before the countdown.</summary>
    [RelayCommand]
    private void Postpone() => Reset(_lastTick);

    private void Reset(DateTimeOffset? quietSince)
    {
        _quietSince = quietSince;
        _installAt = null;
        Notice = null;
    }
}
