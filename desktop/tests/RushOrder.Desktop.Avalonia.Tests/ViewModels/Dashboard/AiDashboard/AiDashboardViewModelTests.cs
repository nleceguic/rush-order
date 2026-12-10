using Avalonia.Headless.XUnit;
using RushOrder.Desktop.Avalonia.Navigation;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Avalonia.ViewModels.Dashboard;
using RushOrder.Desktop.Avalonia.ViewModels.Dashboard.AiDashboard;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.ViewModels.Dashboard.AiDashboard;

public class AiDashboardViewModelTests
{
    // [AvaloniaFact]: OnKitchenAlert marshals onto the UI dispatcher.
    [AvaloniaFact]
    public async Task KitchenAlert_patches_only_the_AiDashboard_Alerts_widget()
    {
        var services = TestServices.Offline();
        var analytics = services.Analytics();
        using var vm = new AiDashboardViewModel(
            new TodayForecastWidgetViewModel(analytics, services.Session, services.Time),
            new SuggestionOfTheDayWidgetViewModel(analytics, services.Session, services.Time),
            new AlertsWidgetViewModel(services.Dashboard(), new NavigationService()),
            new KitchenEtaWidgetViewModel(analytics, services.Session),
            services.Realtime());

        await vm.OnKitchenAlert("Horno 2 fuera de servicio", "Critical");

        Assert.Equal("Horno 2 fuera de servicio", vm.Alerts.Alerts[0].Message);
    }
}
