using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Avalonia.Headless.XUnit;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Avalonia.ViewModels.Access;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.ViewModels.Access;

public class PairingViewModelTests
{
    private static readonly Guid OtherRestaurantId = Guid.Parse("33333333-3333-3333-3333-333333333333");

    [AvaloniaFact]
    public async Task An_owner_names_the_terminal_and_the_PIN_screen_follows()
    {
        using var app = new ShellHarness(paired: false);
        SetUpPairingApi(app.Api);
        var pairing = Assert.IsType<PairingViewModel>(app.Shell.Current);

        await SignInAsync(pairing, "owner@demo.com");
        Assert.Equal(PairingStep.Terminal, pairing.Step);
        Assert.False(pairing.ChoosesRestaurant);

        pairing.TerminalName = "  Barra  ";
        await pairing.PairCommand.ExecuteAsync(null);

        var stored = app.Store.Stored!;
        Assert.Equal(("paired-token", "Barra", "El Rincón del Chef"), (stored.Token, stored.TerminalName, stored.RestaurantName));
        var pair = app.Api.Requests.Single(r => r.Path == "api/v1/terminals");
        Assert.Equal("pairing-access", pair.BearerToken);
        Assert.Contains(app.Api.Requests, r => r.Path == "api/v1/auth/logout" && r.BearerToken == "pairing-access");

        var login = Assert.IsType<LoginViewModel>(app.Shell.Current);
        Assert.Equal("Barra", login.Terminal.TerminalName);
    }

    [AvaloniaFact]
    public async Task The_MFA_code_is_asked_when_the_account_has_it_on()
    {
        using var app = new ShellHarness(paired: false);
        SetUpPairingApi(app.Api, mfa: true);
        var pairing = Assert.IsType<PairingViewModel>(app.Shell.Current);

        await SignInAsync(pairing, "owner@demo.com");
        Assert.True(pairing.Credentials.IsMfaStep);
        Assert.Equal(PairingStep.Credentials, pairing.Step);

        pairing.Credentials.MfaCode = "123456";
        await pairing.Credentials.SubmitCommand.ExecuteAsync(null);

        Assert.Equal(PairingStep.Terminal, pairing.Step);
    }

    [AvaloniaFact]
    public async Task A_waiter_cannot_pair_a_terminal()
    {
        using var app = new ShellHarness(paired: false);
        SetUpPairingApi(app.Api, role: "Waiter");
        var pairing = Assert.IsType<PairingViewModel>(app.Shell.Current);

        await SignInAsync(pairing, "waiter@demo.com");

        Assert.Equal(PairingStep.Credentials, pairing.Step);
        Assert.Equal("Solo el propietario o un encargado pueden emparejar un terminal.", pairing.Credentials.Error);
        Assert.Contains(app.Api.Requests, r => r.Path == "api/v1/auth/logout");
    }

    [AvaloniaFact]
    public async Task A_wrong_password_says_so()
    {
        using var app = new ShellHarness(paired: false);
        app.Api.On("api/v1/auth/login", _ => StubApi.Problem(HttpStatusCode.UnprocessableEntity, "Invalid email or password."));
        var pairing = Assert.IsType<PairingViewModel>(app.Shell.Current);

        await SignInAsync(pairing, "owner@demo.com");

        Assert.Equal("Email o contraseña incorrectos.", pairing.Credentials.Error);
    }

    [AvaloniaFact]
    public async Task A_manager_of_several_restaurants_picks_one()
    {
        using var app = new ShellHarness(paired: false);
        SetUpPairingApi(app.Api, restaurants: [DemoTerminal.RestaurantId, OtherRestaurantId]);
        var pairing = Assert.IsType<PairingViewModel>(app.Shell.Current);

        await SignInAsync(pairing, "owner@demo.com");
        Assert.True(pairing.ChoosesRestaurant);
        pairing.SelectedRestaurant = pairing.Restaurants.Single(r => r.Id == OtherRestaurantId);
        pairing.TerminalName = "Terraza";
        await pairing.PairCommand.ExecuteAsync(null);

        Assert.Equal(OtherRestaurantId, app.Store.Stored!.RestaurantId);
    }

    [AvaloniaFact]
    public async Task The_terminal_name_is_required_and_limited_to_60_characters()
    {
        using var app = new ShellHarness(paired: false);
        SetUpPairingApi(app.Api);
        var pairing = Assert.IsType<PairingViewModel>(app.Shell.Current);
        await SignInAsync(pairing, "owner@demo.com");

        pairing.TerminalName = "   ";
        Assert.False(pairing.PairCommand.CanExecute(null));
        pairing.TerminalName = new string('a', 61);
        Assert.False(pairing.PairCommand.CanExecute(null));
        pairing.TerminalName = "Sala 2";
        Assert.True(pairing.PairCommand.CanExecute(null));
    }

    private static async Task SignInAsync(PairingViewModel pairing, string email)
    {
        pairing.Credentials.Email = email;
        pairing.Credentials.Password = "Demo1234!";
        await pairing.Credentials.SubmitCommand.ExecuteAsync(null);
    }

    private static void SetUpPairingApi(StubApi api, string role = "Owner", bool mfa = false, Guid[]? restaurants = null)
    {
        restaurants ??= [DemoTerminal.RestaurantId];
        var who = DemoTerminal.Owner with { Role = role };
        var tokens = DemoTerminal.Tokens(who, "pairing-access", "pairing-refresh") with
        {
            User = new { id = who.Id, email = who.Email, role, restaurants },
        };

        api.OnData("api/v1/auth/login", mfa
            ? new DemoTerminal.LoginBody(true, "temp-token", null, null, null, null)
            : tokens);
        api.OnData("api/v1/auth/mfa/verify", tokens);
        api.OnData("api/v1/restaurants", new object[]
        {
            new { id = DemoTerminal.RestaurantId, name = "El Rincón del Chef", logoUrl = (string?)null, currency = "EUR", timezone = "Europe/Madrid" },
            new { id = OtherRestaurantId, name = "La Terraza", logoUrl = (string?)null, currency = "EUR", timezone = "Europe/Madrid" },
            new { id = Guid.NewGuid(), name = "De otro encargado", logoUrl = (string?)null, currency = "EUR", timezone = "Europe/Madrid" },
        });
        api.On("api/v1/terminals", request =>
        {
            var body = request.Content!.ReadFromJsonAsync<JsonElement>().GetAwaiter().GetResult();
            return StubApi.Data(new
            {
                terminal = new { id = DemoTerminal.TerminalId, restaurantId = body.GetProperty("restaurantId").GetGuid(), name = body.GetProperty("name").GetString() },
                token = "paired-token",
            }, HttpStatusCode.Created);
        });
    }
}
