using RushOrder.Desktop.Avalonia.Audio;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Avalonia.ViewModels.Shell;
using RushOrder.Desktop.Core.Hubs;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.Audio;

public class NewOrderAlertTests
{
    private static readonly OrderReceivedPayload Arrived = new(
        Guid.NewGuid(), "#1", Guid.NewGuid(), Guid.NewGuid(), "Mesa 4", "Pending", "QR", [], 0, "EUR", null, TestServices.Now);

    private static (TestServices Services, NewOrderAlert Alert) Alert()
    {
        var services = new TestServices();
        return (services, new NewOrderAlert(services.Realtime(), services.Navigation, services.Preferences, services.Sound));
    }

    [Theory]
    [InlineData(Routes.Home)]
    [InlineData(Routes.Tables)]
    [InlineData(Routes.Orders)]
    [InlineData(Routes.Menu)]
    [InlineData(Routes.Settings)]
    public async Task A_new_order_sounds_on_whichever_screen_is_open(string route)
    {
        var (services, alert) = Alert();
        using var _ = alert;
        services.Preferences.Save(services.Preferences.Current with { SoundVolume = 40 });
        services.Navigation.NavigateTo(route);

        await alert.OnOrderReceived(Arrived);

        Assert.Equal([40], services.Sound.Volumes);
    }

    [Fact]
    public async Task A_screen_the_terminal_silenced_stays_quiet()
    {
        var (services, alert) = Alert();
        using var _ = alert;
        services.Preferences.Save(services.Preferences.Current with { SilentScreens = [Routes.Tables] });

        services.Navigation.NavigateTo(Routes.Tables);
        await alert.OnOrderReceived(Arrived);
        services.Navigation.NavigateTo(Routes.Orders);
        await alert.OnOrderReceived(Arrived);

        Assert.Single(services.Sound.Volumes);
    }

    // The kitchen screen beeps per new dish, so a whole order arriving is left to it.
    [Fact]
    public async Task The_kitchen_screen_is_left_to_its_own_beep()
    {
        var (services, alert) = Alert();
        using var _ = alert;
        services.Navigation.NavigateTo(Routes.Kitchen);

        await alert.OnOrderReceived(Arrived);

        Assert.Empty(services.Sound.Volumes);
    }
}
