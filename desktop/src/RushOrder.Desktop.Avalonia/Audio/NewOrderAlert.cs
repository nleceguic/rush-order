using RushOrder.Desktop.Avalonia.Navigation;
using RushOrder.Desktop.Avalonia.ViewModels.Shell;
using RushOrder.Desktop.Core.Hubs;
using RushOrder.Desktop.Core.Realtime;
using RushOrder.Desktop.Core.Terminals;

namespace RushOrder.Desktop.Avalonia.Audio;

/// <summary>Beeps when an order arrives, whatever screen is open, unless this terminal silenced it.
/// One per shift: screens are only built once visited, so none of them can be the one to listen.</summary>
public sealed class NewOrderAlert : IDisposable
{
    private readonly RealtimeService _realtime;
    private readonly INavigationService _nav;
    private readonly TerminalPreferencesStore _preferences;
    private readonly INotificationSound _sound;

    public NewOrderAlert(
        RealtimeService realtime, INavigationService nav, TerminalPreferencesStore preferences, INotificationSound sound)
    {
        _realtime = realtime;
        _nav = nav;
        _preferences = preferences;
        _sound = sound;
        _realtime.OrderReceived += OnOrderReceived;
    }

    // Internal so tests can raise it: the hub is not connected there.
    internal Task OnOrderReceived(OrderReceivedPayload _)
    {
        // The kitchen screen beeps per new dish, which also covers more dishes on a ticket.
        if (_nav.CurrentRoute is { } route && route != Routes.Kitchen && _preferences.Current.SoundsOn(route))
            _sound.PlayNewOrder(_preferences.Current.SoundVolume);
        return Task.CompletedTask;
    }

    public void Dispose() => _realtime.OrderReceived -= OnOrderReceived;
}
