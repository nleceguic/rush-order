using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using RushOrder.Desktop.Avalonia.Controls;
using RushOrder.Desktop.Avalonia.Navigation;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Avalonia.ViewModels;
using RushOrder.Desktop.Avalonia.ViewModels.Dashboard;
using RushOrder.Desktop.Avalonia.Views.Dashboard;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.Views;

public class WidgetViewTests
{
    [AvaloniaFact]
    public async Task An_offline_widget_says_so_offers_a_retry_and_hides_its_figures()
    {
        var vm = new AvgTicketWidgetViewModel(TestServices.Offline().Dashboard());
        var card = Card(Show(new AvgTicketWidgetView { DataContext = vm }));

        await vm.InitializeAsync();
        Dispatcher.UIThread.RunJobs();

        Assert.True(card.FindControl<StackPanel>("FailurePanel")!.IsEffectivelyVisible);
        Assert.Equal("Sin conexión", card.FindControl<TextBlock>("FailureTitle")!.Text);
        Assert.Equal("No se puede contactar con el servidor.", card.FindControl<TextBlock>("FailureMessage")!.Text);
        var retry = card.FindControl<Button>("RetryButton")!;
        Assert.True(retry.IsEffectivelyVisible);
        Assert.True(retry.MinHeight >= 44);
        Assert.DoesNotContain(VisibleTexts(card), t => t.Contains('€'));
    }

    [AvaloniaFact]
    public async Task Retry_reloads_and_shows_the_figures_once_the_API_answers()
    {
        var services = TestServices.Offline().WithDashboard();
        var vm = new AvgTicketWidgetViewModel(services.Dashboard());
        var card = Card(Show(new AvgTicketWidgetView { DataContext = vm }));
        await vm.InitializeAsync();
        Dispatcher.UIThread.RunJobs();

        services.Api.Unreachable = false;
        Click(card.FindControl<Button>("RetryButton")!);
        await WaitUntil(() => vm.State == WidgetLoadState.Ready);
        Dispatcher.UIThread.RunJobs();

        Assert.False(card.FindControl<StackPanel>("FailurePanel")!.IsEffectivelyVisible);
        Assert.Contains(VisibleTexts(card), t => t.Contains("31"));
    }

    [AvaloniaFact]
    public async Task Without_the_API_the_dashboard_shows_no_figures_at_all()
    {
        var services = TestServices.Offline();
        var data = services.Dashboard();
        var nav = new NavigationService();
        using var vm = new DashboardViewModel(
            new RevenueWidgetViewModel(data), new ActiveOrdersWidgetViewModel(data, nav),
            new TablesWidgetViewModel(data, nav), new AvgTicketWidgetViewModel(data),
            new AlertsWidgetViewModel(data, nav), new ReservationsWidgetViewModel(data), services.Realtime());
        var view = Show(new DashboardView { DataContext = vm });

        await Task.WhenAll(vm.Revenue.InitializeAsync(), vm.Orders.InitializeAsync(), vm.Tables.InitializeAsync(),
            vm.Ticket.InitializeAsync(), vm.Alerts.InitializeAsync(), vm.Reservations.InitializeAsync());
        Dispatcher.UIThread.RunJobs();

        var cards = view.GetVisualDescendants().OfType<KpiCardBase>().ToList();
        Assert.Equal(6, cards.Count);
        Assert.All(cards, c => Assert.True(c.FindControl<StackPanel>("FailurePanel")!.IsEffectivelyVisible));
        Assert.DoesNotContain(VisibleTexts(view), t => t.Any(char.IsDigit));
    }

    private static T Show<T>(T content) where T : Control
    {
        var window = new Window { Content = content, Width = 1280, Height = 800 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return content;
    }

    private static void Click(Button button)
    {
        var window = (Window)TopLevel.GetTopLevel(button)!;
        var center = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
        window.MouseDown(center, MouseButton.Left);
        window.MouseUp(center, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>The named parts belong to the card's own name scope, not the widget view's.</summary>
    private static KpiCardBase Card(Control view) => view.GetVisualDescendants().OfType<KpiCardBase>().Single();

    private static IEnumerable<string> VisibleTexts(Control root) =>
        root.GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text))
            .Select(t => t.Text!);

    private static async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("Condition not met in time.");
            await Task.Delay(10);
            Dispatcher.UIThread.RunJobs();
        }
    }
}
