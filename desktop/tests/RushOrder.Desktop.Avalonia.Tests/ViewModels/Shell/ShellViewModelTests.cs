using System.Reflection;
using Avalonia.Headless.XUnit;
using RushOrder.Desktop.Avalonia.Navigation;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Avalonia.ViewModels.Access;
using RushOrder.Desktop.Avalonia.ViewModels.Dashboard;
using RushOrder.Desktop.Avalonia.ViewModels.Shell;
using RushOrder.Desktop.Core.Realtime;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.ViewModels.Shell;

public class ShellViewModelTests
{
    [AvaloniaFact]
    public void An_unpaired_terminal_opens_on_pairing()
    {
        using var app = new ShellHarness(paired: false);

        Assert.IsType<PairingViewModel>(app.Shell.Current);
    }

    [AvaloniaFact]
    public void A_paired_terminal_opens_on_the_PIN_screen()
    {
        using var app = new ShellHarness();

        Assert.Equal("Sala 1", app.Login.Terminal.TerminalName);
    }

    [AvaloniaTheory]
    [InlineData("Owner")]
    [InlineData("Manager")]
    public async Task Owners_and_managers_land_on_Inicio_with_the_management_sidebar(string role)
    {
        using var app = new ShellHarness();

        await app.SignInAsync(role == "Owner" ? DemoTerminal.Owner : DemoTerminal.Manager);

        var workspace = app.Workspace;
        Assert.Equal(Routes.Home, workspace.ActiveRoute);
        Assert.IsType<DashboardViewModel>(workspace.CurrentContent);
        Assert.True(workspace.Layout.ShowsSidebar);
        Assert.Equal("GESTIÓN", workspace.SectionHeading);
        Assert.Equal(["Inicio", "Mesas", "Pedidos", "Cocina", "Carta", "Ajustes"], workspace.NavEntries.Select(e => e.Label));
        Assert.True(workspace.NavEntries[0].IsActive);
        Assert.False(app.Shell.IsFullScreen);
    }

    [AvaloniaFact]
    public async Task Waiters_land_on_Mesas_with_tables_and_orders_only()
    {
        using var app = new ShellHarness();

        await app.SignInAsync(DemoTerminal.Waiter);

        var workspace = app.Workspace;
        Assert.Equal(Routes.Tables, workspace.ActiveRoute);
        Assert.Equal("SALA", workspace.SectionHeading);
        Assert.Equal(["Mesas", "Pedidos"], workspace.NavEntries.Select(e => e.Label));
        Assert.Equal(("Miguel", "ML", "Camarero"), (workspace.UserName, workspace.UserInitials, workspace.UserRoleLabel));
    }

    [AvaloniaFact]
    public async Task Kitchen_staff_land_on_Cocina_full_screen_without_a_sidebar()
    {
        using var app = new ShellHarness();

        await app.SignInAsync(DemoTerminal.Kitchen);

        var workspace = app.Workspace;
        Assert.Equal(Routes.Kitchen, workspace.ActiveRoute);
        Assert.False(workspace.Layout.ShowsSidebar);
        Assert.Empty(workspace.NavEntries);
        Assert.True(app.Shell.IsFullScreen);
    }

    [AvaloniaFact]
    public async Task A_shift_signs_the_session_in_for_the_terminal_restaurant()
    {
        using var app = new ShellHarness();

        await app.SignInAsync(DemoTerminal.Manager);

        Assert.Equal(DemoTerminal.Manager.Id, app.Session.CurrentUser!.Id);
        Assert.Equal("SM", app.Session.CurrentUser.Initials);
        Assert.Equal(DemoTerminal.RestaurantId, app.Session.CurrentRestaurant!.Id);
        Assert.Equal("El Rincón del Chef", app.Workspace.RestaurantName);
    }

    [AvaloniaFact]
    public async Task A_platform_admin_cannot_start_a_shift_on_a_terminal()
    {
        using var app = new ShellHarness();
        app.Demo.People.Add(DemoTerminal.Admin);
        await app.Login.LoadStaffCommand.ExecuteAsync(null);

        await app.SignInAsync(DemoTerminal.Admin);

        Assert.Equal("Tu cuenta no tiene acceso a los terminales del restaurante.", app.Login.Error);
        Assert.False(app.Session.IsAuthenticated);
    }

    [AvaloniaFact]
    public async Task Closing_the_shift_goes_back_to_the_PIN_screen_and_revokes_the_session()
    {
        using var app = new ShellHarness();
        await app.SignInAsync(DemoTerminal.Owner);

        app.Workspace.EndShiftCommand.Execute(null);

        Assert.IsType<LoginViewModel>(app.Shell.Current);
        Assert.Null(app.Login.Notice);
        Assert.False(app.Session.IsAuthenticated);
        await Eventually.UntilAsync(() => app.Api.Requests.Any(r => r.Path == "api/v1/auth/logout"));
        Assert.Equal("access-token", app.Api.Requests.Single(r => r.Path == "api/v1/auth/logout").BearerToken);
    }

    [AvaloniaFact]
    public async Task Closing_the_shift_disposes_its_screens_and_drops_every_hub_handler()
    {
        using var app = new ShellHarness();
        await app.SignInAsync(DemoTerminal.Manager);
        var dashboard = Assert.IsType<DashboardViewModel>(app.Workspace.CurrentContent);
        Assert.NotEmpty(HubHandlers(app.Realtime));

        app.Workspace.EndShiftCommand.Execute(null);

        Assert.Empty(HubHandlers(app.Realtime));

        // The next shift builds its screens afresh.
        await app.SignInAsync(DemoTerminal.Manager);
        Assert.NotSame(dashboard, app.Workspace.CurrentContent);
    }

    [AvaloniaFact]
    public async Task Going_back_to_a_screen_finds_it_as_it_was_left()
    {
        using var app = new ShellHarness();
        await app.SignInAsync(DemoTerminal.Manager);
        var workspace = app.Workspace;
        var home = workspace.CurrentContent;
        var tables = workspace.NavEntries.Single(e => e.RouteKey == Routes.Tables);
        var orders = workspace.NavEntries.Single(e => e.RouteKey == Routes.Orders);

        workspace.NavigateCommand.Execute(tables);
        var tablesScreen = workspace.CurrentContent;
        workspace.NavigateCommand.Execute(orders);
        workspace.NavigateCommand.Execute(tables);

        Assert.Same(tablesScreen, workspace.CurrentContent);
        Assert.True(tables.IsActive);
        Assert.False(orders.IsActive);

        workspace.NavigateCommand.Execute(workspace.NavEntries[0]);
        Assert.Same(home, workspace.CurrentContent);
    }

    [AvaloniaFact]
    public async Task The_orders_entry_counts_new_orders()
    {
        using var app = new ShellHarness();
        app.Api.OnData("api/v1/orders", Enumerable.Range(0, 3).Select(_ => new { }).ToArray());

        await app.SignInAsync(DemoTerminal.Waiter);

        var orders = app.Workspace.NavEntries.Single(e => e.RouteKey == Routes.Orders);
        await Eventually.UntilAsync(() => orders.BadgeCount == 3);
        Assert.Contains(app.Api.Requests, r => r.Path == "api/v1/orders" && r.Query.Contains("status=Pending"));
    }

    [AvaloniaFact]
    public async Task Fifteen_idle_minutes_close_the_shift()
    {
        using var app = new ShellHarness();
        await app.SignInAsync(DemoTerminal.Waiter);

        app.Time.Advance(TimeSpan.FromMinutes(14));
        app.Workspace.CheckIdle();
        Assert.IsType<WorkspaceViewModel>(app.Shell.Current);

        app.Time.Advance(TimeSpan.FromMinutes(1));
        app.Workspace.CheckIdle();

        Assert.Equal("Turno cerrado por inactividad.", app.Login.Notice);
        Assert.False(app.Session.IsAuthenticated);
    }

    [AvaloniaFact]
    public async Task Activity_restarts_the_countdown()
    {
        using var app = new ShellHarness();
        await app.SignInAsync(DemoTerminal.Waiter);

        app.Time.Advance(TimeSpan.FromMinutes(10));
        app.Shell.RegisterActivity();
        app.Time.Advance(TimeSpan.FromMinutes(10));
        app.Workspace.CheckIdle();

        Assert.IsType<WorkspaceViewModel>(app.Shell.Current);
    }

    [AvaloniaFact]
    public async Task The_idle_timeout_comes_from_configuration()
    {
        using var app = new ShellHarness(paired: true, ("Shift:IdleTimeout", "00:05:00"));
        await app.SignInAsync(DemoTerminal.Owner);

        app.Time.Advance(TimeSpan.FromMinutes(5));
        app.Workspace.CheckIdle();

        Assert.IsType<LoginViewModel>(app.Shell.Current);
    }

    [AvaloniaFact]
    public async Task A_kitchen_shift_never_closes_for_inactivity()
    {
        using var app = new ShellHarness();
        await app.SignInAsync(DemoTerminal.Kitchen);

        app.Time.Advance(TimeSpan.FromHours(8));
        app.Workspace.CheckIdle();

        Assert.IsType<WorkspaceViewModel>(app.Shell.Current);
        Assert.False(app.Workspace.ClosesWhenIdle);
    }

    [AvaloniaFact]
    public async Task A_manager_on_the_kitchen_screen_is_not_signed_out_and_gets_a_full_timeout_on_leaving_it()
    {
        using var app = new ShellHarness();
        await app.SignInAsync(DemoTerminal.Manager);
        var workspace = app.Workspace;
        workspace.NavigateCommand.Execute(workspace.NavEntries.Single(e => e.RouteKey == Routes.Kitchen));

        app.Time.Advance(TimeSpan.FromHours(1));
        workspace.CheckIdle();
        Assert.IsType<WorkspaceViewModel>(app.Shell.Current);

        workspace.NavigateCommand.Execute(workspace.NavEntries[0]);
        app.Time.Advance(TimeSpan.FromMinutes(14));
        workspace.CheckIdle();
        Assert.IsType<WorkspaceViewModel>(app.Shell.Current);

        app.Time.Advance(TimeSpan.FromMinutes(1));
        workspace.CheckIdle();
        Assert.IsType<LoginViewModel>(app.Shell.Current);
    }

    [AvaloniaFact]
    public async Task A_session_ended_by_the_API_closes_the_shift()
    {
        using var app = new ShellHarness();
        await app.SignInAsync(DemoTerminal.Owner);

        // What the token refresher does when the API refuses the refresh token.
        app.Session.SignOut();
        await Eventually.UntilAsync(() => app.Shell.Current is LoginViewModel);

        Assert.Equal("La sesión ha caducado. Vuelve a entrar.", app.Login.Notice);
    }

    [AvaloniaFact]
    public async Task Pairing_again_forgets_the_stored_credential()
    {
        using var app = new ShellHarness();

        app.Login.PairAgainCommand.Execute(null);

        Assert.IsType<PairingViewModel>(app.Shell.Current);
        Assert.Null(app.Store.Stored);
    }

    /// <summary>Every handler attached to the hub events the screens and the badge listen to.</summary>
    private static List<Delegate> HubHandlers(RealtimeService realtime) =>
        typeof(RealtimeService).GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
            .Where(f => typeof(Delegate).IsAssignableFrom(f.FieldType))
            .Select(f => f.GetValue(realtime) as Delegate)
            .Where(d => d is not null)
            .SelectMany(d => d!.GetInvocationList())
            .ToList();
}
