using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using RushOrder.Desktop.Core.Terminals;

namespace RushOrder.Desktop.Avalonia.Tests.Support;

/// <summary>The demo tenant as the API seeds it: terminal "Sala 1", four people with PIN 1234.
/// The PIN login behaves like the API: a wrong PIN is a 422, and the fifth wrong one in a row
/// for a person locks them out with the API's own message.</summary>
public sealed class DemoTerminal
{
    public const string Token = "demo-sala1-token";
    public const string Pin = "1234";
    public const string LockoutDetail = "Too many failed attempts. Try again in a few minutes.";
    public const string LockoutCode = "auth.pin_locked";

    public static readonly Guid RestaurantId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public static readonly Guid TerminalId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    public static readonly Staff Owner = new(Guid.Parse("a0000000-0000-0000-0000-000000000001"), "Carlos", "CG", "Owner", "owner@demo.com");
    public static readonly Staff Manager = new(Guid.Parse("a0000000-0000-0000-0000-000000000002"), "Sofía", "SM", "Manager", "manager@demo.com");
    public static readonly Staff Waiter = new(Guid.Parse("a0000000-0000-0000-0000-000000000003"), "Miguel", "ML", "Waiter", "waiter@demo.com");
    public static readonly Staff Kitchen = new(Guid.Parse("a0000000-0000-0000-0000-000000000004"), "Lucía", "LS", "Kitchen", "kitchen@demo.com");
    public static readonly Staff Admin = new(Guid.Parse("a0000000-0000-0000-0000-000000000005"), "Root", "RT", "Admin", "admin@demo.com");

    public static readonly TerminalCredential Credential =
        new(Token, TerminalId, "Sala 1", RestaurantId, "El Rincón del Chef");

    private readonly Dictionary<Guid, int> _failures = new();

    public List<Staff> People { get; } = [Owner, Manager, Waiter, Kitchen];

    public static LoginBody Tokens(Staff who, string access = "access-token", string refresh = "refresh-token") =>
        new(false, null, access, refresh, TestServices.Now.AddMinutes(15),
            new { id = who.Id, email = who.Email, role = who.Role, restaurants = new[] { RestaurantId } });

    public DemoTerminal(StubApi api)
    {
        api.On("api/v1/auth/terminal/staff", request =>
            request.Headers.TryGetValues(TerminalApiClient.TerminalTokenHeader, out var token) && token.Single() == Token
                ? StubApi.Data(People.Select(p => new { userId = p.Id, displayName = p.Name, initials = p.Initials, role = p.Role }).ToArray())
                : StubApi.Problem(HttpStatusCode.Unauthorized, "Invalid terminal token."));

        api.On("api/v1/auth/pin-login", request =>
        {
            if (!request.Headers.TryGetValues(TerminalApiClient.TerminalTokenHeader, out var token) || token.Single() != Token)
                return StubApi.Problem(HttpStatusCode.Unauthorized, "Invalid terminal token.");

            var body = request.Content!.ReadFromJsonAsync<JsonElement>().GetAwaiter().GetResult();
            var userId = body.GetProperty("userId").GetGuid();
            var pin = body.GetProperty("pin").GetString();

            if (_failures.GetValueOrDefault(userId) >= 5) return StubApi.Problem(HttpStatusCode.UnprocessableEntity, LockoutDetail, LockoutCode);
            var who = People.Concat([Admin]).FirstOrDefault(p => p.Id == userId);
            if (who is null || pin != Pin)
            {
                var failures = _failures[userId] = _failures.GetValueOrDefault(userId) + 1;
                return failures >= 5
                    ? StubApi.Problem(HttpStatusCode.UnprocessableEntity, LockoutDetail, LockoutCode)
                    : StubApi.Problem(HttpStatusCode.UnprocessableEntity, "Invalid PIN.");
            }

            _failures.Remove(userId);
            return StubApi.Data(Tokens(who));
        });

        api.On("api/v1/auth/logout", _ => new HttpResponseMessage(HttpStatusCode.NoContent));
        api.OnData("api/v1/orders", Array.Empty<object>());
    }

    public sealed record Staff(Guid Id, string Name, string Initials, string Role, string Email);

    public sealed record LoginBody(
        bool RequiresMfa, string? TempToken, string? AccessToken, string? RefreshToken, DateTimeOffset? ExpiresAt, object? User);
}

public sealed class InMemoryCredentialStore : ITerminalCredentialStore
{
    public TerminalCredential? Stored { get; set; }

    public TerminalCredential? Load() => Stored;
    public void Save(TerminalCredential credential) => Stored = credential;
    public void Clear() => Stored = null;
}
