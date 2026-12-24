using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Avalonia.Tests.ViewModels.Orders;
using RushOrder.Desktop.Avalonia.ViewModels.Access;
using RushOrder.Desktop.Avalonia.ViewModels.Kitchen;
using RushOrder.Desktop.Avalonia.ViewModels.Shell;
using RushOrder.Desktop.Avalonia.Views.Access;
using RushOrder.Desktop.Avalonia.Views.Kitchen;
using RushOrder.Desktop.Avalonia.Views.Shell;
using RushOrder.Desktop.Core.Connectivity;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.Views;

public class MainWindowTests
{
    [AvaloniaFact]
    public async Task The_PIN_screen_shows_the_staff_and_the_typed_PIN()
    {
        using var app = new ShellHarness();
        var window = new MainWindow { DataContext = app.Shell };
        window.Show();
        await Eventually.UntilAsync(() => app.Login.StaffState == StaffListState.Ready);
        Dispatcher.UIThread.RunJobs();

        var view = window.GetVisualDescendants().OfType<LoginView>().Single();
        var staffList = view.FindControl<ListBox>("StaffList")!;
        Assert.Equal(4, staffList.ItemCount);
        Assert.False(view.FindControl<Button>("StartShiftButton")!.IsEffectivelyEnabled);
        // A screen reader names each person, not the type behind the card.
        var first = staffList.ContainerFromIndex(0)!;
        Assert.Equal($"{app.Login.Staff[0].DisplayName}, {app.Login.Staff[0].RoleLabel}",
            global::Avalonia.Automation.AutomationProperties.GetName(first));

        app.Login.SelectedStaff = app.Login.Staff[0];
        foreach (var d in "1234") app.Login.PressDigitCommand.Execute(d.ToString());
        Dispatcher.UIThread.RunJobs();

        Assert.True(view.FindControl<Button>("StartShiftButton")!.IsEffectivelyEnabled);
        Assert.Equal("Empezar turno", view.FindControl<Button>("StartShiftButton")!.Content);
    }

    [AvaloniaFact]
    public async Task The_sidebar_shows_the_role_navigation_and_follows_the_connectivity_service()
    {
        using var app = new ShellHarness();
        var window = new MainWindow { DataContext = app.Shell };
        window.Show();
        await app.SignInAsync(DemoTerminal.Waiter);
        Dispatcher.UIThread.RunJobs();

        var view = window.GetVisualDescendants().OfType<WorkspaceView>().Single();
        Assert.True(view.FindControl<Border>("Sidebar")!.IsVisible);
        Assert.Equal(["Mesas", "Pedidos"],
            view.GetVisualDescendants().OfType<RushOrder.Desktop.Avalonia.Controls.SidebarItem>().Select(i => (string)i.Content!));
        Assert.Equal("ML", view.FindControl<TextBlock>("UserInitials")!.Text);

        var label = view.FindControl<TextBlock>("ConnectivityLabel")!;
        var connectivity = app.Services.GetRequiredService<ConnectivityService>();
        connectivity.ReportApiReachable(synced: true);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("En línea", label.Text);

        connectivity.ReportApiUnreachable();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Sin conexión", label.Text);
    }

    [AvaloniaFact]
    public async Task A_dialog_dims_the_sidebar_too_and_takes_its_clicks()
    {
        using var app = new ShellHarness();
        var window = new MainWindow { DataContext = app.Shell };
        window.Show();
        await app.SignInAsync(DemoTerminal.Waiter);
        var workspace = app.Workspace;
        workspace.NavigateCommand.Execute(workspace.NavEntries.Single(e => e.RouteKey == Routes.Orders));
        Dispatcher.UIThread.RunJobs();

        var view = window.GetVisualDescendants().OfType<WorkspaceView>().Single();
        var scrim = view.FindControl<Border>("SidebarScrim")!;
        Assert.False(scrim.IsVisible);

        var orders = Assert.IsType<RushOrder.Desktop.Avalonia.ViewModels.Orders.OrdersViewModel>(workspace.CurrentContent);
        orders.NewOrder.ShowNew(null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(scrim.IsVisible);
        // Hit testing reads the rendered scene, which lags the visual tree until the next frame.
        window.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
        var sidebar = view.FindControl<Border>("Sidebar")!;
        var onFirstItem = view.GetVisualDescendants().OfType<RushOrder.Desktop.Avalonia.Controls.SidebarItem>().First()
            .TranslatePoint(new global::Avalonia.Point(20, 20), window)!.Value;
        Assert.Same(scrim, window.InputHitTest(onFirstItem));
        Assert.Equal(sidebar.Bounds.Size, scrim.Bounds.Size);

        orders.NewOrder.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.False(scrim.IsVisible);
    }

    [AvaloniaFact]
    public async Task A_kitchen_shift_hides_the_sidebar_and_goes_full_screen()
    {
        using var app = new ShellHarness();
        var window = new MainWindow { DataContext = app.Shell };
        window.Show();
        await app.SignInAsync(DemoTerminal.Kitchen);
        Dispatcher.UIThread.RunJobs();

        var view = window.GetVisualDescendants().OfType<WorkspaceView>().Single();
        Assert.False(view.FindControl<Border>("Sidebar")!.IsEffectivelyVisible);
        Assert.Equal(WindowState.FullScreen, window.WindowState);

        var exit = window.GetVisualDescendants().OfType<KitchenView>().Single().FindControl<Button>("ExitButton")!;
        exit.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.IsType<LoginViewModel>(app.Shell.Current);
        Assert.NotEqual(WindowState.FullScreen, window.WindowState);
    }

    [AvaloniaFact]
    public async Task A_manager_gets_the_kitchen_full_screen_and_comes_back_to_the_sidebar()
    {
        using var app = new ShellHarness();
        var window = new MainWindow { DataContext = app.Shell };
        window.Show();
        await app.SignInAsync(DemoTerminal.Manager);

        var workspace = app.Workspace;
        workspace.NavigateCommand.Execute(workspace.NavEntries.Single(e => e.RouteKey == Routes.Kitchen));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(WindowState.FullScreen, window.WindowState);
        Assert.False(workspace.ShowsSidebar);

        workspace.ExitKitchenCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(workspace, app.Shell.Current);
        Assert.Equal(Routes.Home, workspace.ActiveRoute);
        Assert.True(workspace.ShowsSidebar);
        Assert.NotEqual(WindowState.FullScreen, window.WindowState);
    }

    [AvaloniaFact]
    public async Task Bump_bar_keys_reach_the_kitchen_wherever_the_focus_is()
    {
        using var app = new ShellHarness();
        var id = Guid.NewGuid();
        app.Api.OnData($"api/v1/restaurants/{DemoTerminal.RestaurantId}/kitchen", new
        {
            settings = KitchenHarness.Settings(), averageSecondsToday = (int?)null,
            tickets = new[] { KitchenHarness.Ticket(id, status: "Preparing") }, recallable = Array.Empty<object>(),
        });
        var sent = app.Api.Capture($"api/v1/orders/{id}/status", OrdersScreenData.NoContent);
        var window = new MainWindow { DataContext = app.Shell };
        window.Show();
        await app.SignInAsync(DemoTerminal.Kitchen);
        var kitchen = Assert.IsType<KitchenViewModel>(app.Workspace.CurrentContent);
        await Eventually.UntilAsync(() => kitchen.Tickets.Count == 1);
        Dispatcher.UIThread.RunJobs();

        // Enter would toggle the focused dish if the bump bar did not take it first.
        window.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("dish")).Focus();
        window.KeyPressQwerty(PhysicalKey.Digit1, RawInputModifiers.None);
        Assert.True(kitchen.Tickets[0].IsSelected);
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await Eventually.UntilAsync(() => sent.Count == 1);

        Assert.False(kitchen.Tickets[0].Lines[0].IsDone);
        Assert.Equal("Ready", sent[0].GetProperty("status").GetString());
    }
}
