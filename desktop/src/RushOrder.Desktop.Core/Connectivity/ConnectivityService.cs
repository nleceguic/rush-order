namespace RushOrder.Desktop.Core.Connectivity;

public enum ApiConnectionStatus { Unknown, Online, Offline }

public enum RealtimeConnectionStatus { Disconnected, Connecting, Connected, Reconnecting }

/// <param name="LastSyncedAt">When the API last answered a data request successfully.</param>
public sealed record ConnectivitySnapshot(
    ApiConnectionStatus Api,
    RealtimeConnectionStatus Realtime,
    DateTimeOffset? LastSyncedAt)
{
    public static readonly ConnectivitySnapshot Initial =
        new(ApiConnectionStatus.Unknown, RealtimeConnectionStatus.Disconnected, null);
}

/// <summary>Single source of truth for whether the API and the SignalR hub are reachable.
/// Every API call, the health probe and the hub connection report here. Subscribers get the
/// current snapshot immediately and every change after it, on the thread that reported it.</summary>
public sealed class ConnectivityService : IObservable<ConnectivitySnapshot>
{
    private readonly TimeProvider _time;
    private readonly Lock _gate = new();
    private ConnectivitySnapshot _current = ConnectivitySnapshot.Initial;
    private IObserver<ConnectivitySnapshot>[] _observers = [];

    public ConnectivityService(TimeProvider time) => _time = time;

    public ConnectivitySnapshot Current
    {
        get { lock (_gate) return _current; }
    }

    /// <summary>The API answered. <paramref name="synced"/> is true when the answer carried data,
    /// which is what "Sincronizado hace N s" measures; a health probe only proves reachability.</summary>
    public void ReportApiReachable(bool synced) =>
        Update(s => s with
        {
            Api = ApiConnectionStatus.Online,
            LastSyncedAt = synced ? _time.GetUtcNow() : s.LastSyncedAt,
        });

    public void ReportApiUnreachable() => Update(s => s with { Api = ApiConnectionStatus.Offline });

    public void ReportRealtime(RealtimeConnectionStatus status) => Update(s => s with { Realtime = status });

    public IDisposable Subscribe(IObserver<ConnectivitySnapshot> observer)
    {
        ConnectivitySnapshot current;
        lock (_gate)
        {
            _observers = [.. _observers, observer];
            current = _current;
        }
        observer.OnNext(current);
        return new Subscription(this, observer);
    }

    private void Update(Func<ConnectivitySnapshot, ConnectivitySnapshot> change)
    {
        ConnectivitySnapshot next;
        IObserver<ConnectivitySnapshot>[] observers;
        lock (_gate)
        {
            next = change(_current);
            if (next == _current) return;
            _current = next;
            observers = _observers;
        }
        foreach (var observer in observers) observer.OnNext(next);
    }

    private void Unsubscribe(IObserver<ConnectivitySnapshot> observer)
    {
        lock (_gate) _observers = [.. _observers.Where(o => !ReferenceEquals(o, observer))];
    }

    private sealed class Subscription(ConnectivityService owner, IObserver<ConnectivitySnapshot> observer) : IDisposable
    {
        public void Dispose() => owner.Unsubscribe(observer);
    }
}
