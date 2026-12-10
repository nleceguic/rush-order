namespace RushOrder.Desktop.Core.Session;

public sealed record UserInfo(Guid Id, string Email, string DisplayName, string Initials, string Role);

public sealed record RestaurantInfo(Guid Id, string Name, string? LogoUrl);

public sealed record AuthTokens(string AccessToken, string RefreshToken, DateTimeOffset ExpiresAt);

/// <summary>Who is signed in, with which tokens, for which restaurant. Read from HTTP handlers
/// on pool threads and written from the UI, so every change swaps one immutable snapshot.</summary>
public sealed class SessionState
{
    private readonly Lock _gate = new();
    private Snapshot _current = Snapshot.Empty;

    public event Action? Changed;

    public UserInfo? CurrentUser => Current.User;
    public RestaurantInfo? CurrentRestaurant => Current.Restaurant;
    public AuthTokens? Tokens => Current.Tokens;
    public bool IsAuthenticated => Current.Tokens is not null;

    private Snapshot Current
    {
        get { lock (_gate) return _current; }
    }

    public void SignIn(UserInfo user, AuthTokens tokens) =>
        Update(s => s with { User = user, Tokens = tokens });

    public void UpdateTokens(AuthTokens tokens) => Update(s => s with { Tokens = tokens });

    public void SetRestaurant(RestaurantInfo restaurant) => Update(s => s with { Restaurant = restaurant });

    public void SignOut() => Update(_ => Snapshot.Empty);

    private void Update(Func<Snapshot, Snapshot> change)
    {
        lock (_gate)
        {
            var next = change(_current);
            if (next == _current) return;
            _current = next;
        }
        Changed?.Invoke();
    }

    private sealed record Snapshot(UserInfo? User, RestaurantInfo? Restaurant, AuthTokens? Tokens)
    {
        public static readonly Snapshot Empty = new(null, null, null);
    }
}
