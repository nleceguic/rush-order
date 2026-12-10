using Avalonia;
using Avalonia.Headless;
using RushOrder.Desktop.Avalonia.Tests;

[assembly: AvaloniaTestApplication(typeof(TestAppBuilder))]

namespace RushOrder.Desktop.Avalonia.Tests;

/// <summary>Runs <c>[AvaloniaFact]</c> tests inside Avalonia's headless platform with the real
/// <see cref="App"/>, so the tokens and styles load and <c>Dispatcher.UIThread</c> is pumped.
/// View tests build a window and inspect its controls; nothing is drawn.</summary>
public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
}
