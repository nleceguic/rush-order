using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using RushOrder.Desktop.Core.Connectivity;
using RushOrder.Desktop.Core.Offline;

namespace RushOrder.Desktop.Avalonia.ViewModels.Shell;

public enum ConnectivityIndicator { Checking, Online, Offline }

/// <summary>The sidebar's connection card. Reads <see cref="ConnectivityService"/> and re-renders
/// every second so "Sincronizado hace N s" keeps counting. It also says how many changes wait to
/// be sent and how many need someone to look at them.</summary>
public sealed partial class ConnectivityStatusViewModel : ObservableObject, IObserver<ConnectivitySnapshot>, IDisposable
{
    private static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(1);

    private readonly OfflineQueue _queue;
    private readonly TimeProvider _time;
    private readonly IDisposable _subscription;
    private readonly DispatcherTimer _ticker;
    private ConnectivitySnapshot _snapshot = ConnectivitySnapshot.Initial;

    [ObservableProperty] private ConnectivityIndicator _indicator = ConnectivityIndicator.Checking;
    [ObservableProperty] private string _label = "";
    [ObservableProperty] private string _detail = "";

    /// <summary>"Revisar 2 cambios"; null when nothing needs it.</summary>
    [ObservableProperty] private string? _reviewLabel;

    public ConnectivityStatusViewModel(ConnectivityService connectivity, OfflineQueue queue, TimeProvider time)
    {
        _queue = queue;
        _queue.Changed += OnQueueChanged;
        _time = time;
        _subscription = connectivity.Subscribe(this);
        _ticker = new DispatcherTimer(TickInterval, DispatcherPriority.Background, Dispatcher.UIThread, (_, _) => Render());
        Render();
    }

    void IObserver<ConnectivitySnapshot>.OnNext(ConnectivitySnapshot value)
    {
        _snapshot = value;
        // Reports come from HTTP handlers and the hub on pool threads.
        Dispatcher.UIThread.Post(Render);
    }

    void IObserver<ConnectivitySnapshot>.OnError(Exception error) { }
    void IObserver<ConnectivitySnapshot>.OnCompleted() { }

    private void OnQueueChanged() => Dispatcher.UIThread.Post(Render);

    /// <summary>"1 cambio", "2 cambios".</summary>
    public static string Changes(int count) => count == 1 ? "1 cambio" : $"{count} cambios";

    internal void Render()
    {
        var pending = _queue.Pending;
        var conflicts = pending.Count(c => c.Conflict is not null);
        ReviewLabel = conflicts == 0 ? null : $"Revisar {Changes(conflicts)}";
        var unsent = pending.Count - conflicts;
        var snapshot = _snapshot;
        var age = snapshot.LastSyncedAt is { } at ? FormatAge(_time.GetUtcNow() - at) : null;

        (Indicator, Label, Detail) = snapshot.Api switch
        {
            ApiConnectionStatus.Online => (ConnectivityIndicator.Online, "En línea",
                unsent > 0 ? $"Enviando {Changes(unsent)}…" : OnlineDetail(snapshot.Realtime, age)),
            ApiConnectionStatus.Offline => (ConnectivityIndicator.Offline,
                unsent > 0 ? $"Sin conexión · {Changes(unsent)} {(unsent == 1 ? "pendiente" : "pendientes")}" : "Sin conexión",
                age is null ? "Sin datos del servidor" : $"Último dato hace {age}"),
            _ => (ConnectivityIndicator.Checking, "Conectando…", "Comprobando el servidor"),
        };

        // Only tick while there is an age to count.
        _ticker.IsEnabled = age is not null;
    }

    private static string OnlineDetail(RealtimeConnectionStatus realtime, string? age) => realtime switch
    {
        RealtimeConnectionStatus.Reconnecting => "Reconectando el tiempo real…",
        _ when age is null => "Sin sincronizar todavía",
        _ => $"Sincronizado hace {age}",
    };

    internal static string FormatAge(TimeSpan age)
    {
        if (age < TimeSpan.Zero) age = TimeSpan.Zero;
        if (age.TotalSeconds < 60) return $"{(int)age.TotalSeconds} s";
        if (age.TotalMinutes < 60) return $"{(int)age.TotalMinutes} min";
        return $"{(int)age.TotalHours} h";
    }

    public void Dispose()
    {
        _subscription.Dispose();
        _queue.Changed -= OnQueueChanged;
        _ticker.Stop();
    }
}
