using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Avalonia.ViewModels.Access;
using RushOrder.Desktop.Avalonia.Views.Access;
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
        Assert.Equal(4, view.FindControl<ListBox>("StaffList")!.ItemCount);
        Assert.False(view.FindControl<Button>("StartShiftButton")!.IsEffectivelyEnabled);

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
        Assert.False(view.FindControl<Border>("KitchenBar")!.IsVisible);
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
    public async Task A_kitchen_shift_hides_the_sidebar_and_goes_full_screen()
    {
        using var app = new ShellHarness();
        var window = new MainWindow { DataContext = app.Shell };
        window.Show();
        await app.SignInAsync(DemoTerminal.Kitchen);
        Dispatcher.UIThread.RunJobs();

        var view = window.GetVisualDescendants().OfType<WorkspaceView>().Single();
        Assert.False(view.FindControl<Border>("Sidebar")!.IsVisible);
        Assert.True(view.FindControl<Border>("KitchenBar")!.IsVisible);
        Assert.Equal(WindowState.FullScreen, window.WindowState);

        app.Workspace.EndShiftCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.NotEqual(WindowState.FullScreen, window.WindowState);
    }
}
