using Avalonia;
using Avalonia.Headless;
using RushOrder.Desktop.Avalonia.Tests;

[assembly: AvaloniaTestApplication(typeof(TestAppBuilder))]

namespace RushOrder.Desktop.Avalonia.Tests;

/// <summary>Runs <c>[AvaloniaFact]</c> tests inside Avalonia's headless platform with the real
/// <see cref="App"/>, so the tokens and styles load and <c>Dispatcher.UIThread</c> is pumped.
/// Frames are drawn with Skia, as in the app, so the capture tests can photograph a window.</summary>
public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}
