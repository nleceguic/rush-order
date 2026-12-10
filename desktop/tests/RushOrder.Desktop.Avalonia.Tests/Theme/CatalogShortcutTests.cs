#if DEBUG
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using RushOrder.Desktop.Avalonia.Views.Catalog;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.Theme;

// The shortcut exists only in Debug builds, so this test does too.
public class CatalogShortcutTests
{
    [AvaloniaFact]
    public void Ctrl_Shift_K_opens_the_catalog_once()
    {
        var main = new Window { Content = new TextBlock { Text = "Inicio" } };
        CatalogShortcut.Attach(main);
        main.Show();

        Press(main);
        Press(main);

        Assert.Single(main.OwnedWindows.OfType<CatalogWindow>());
    }

    private static void Press(Window window)
    {
        window.KeyPress(Key.K, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.K, "k");
        window.KeyRelease(Key.K, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.K, "k");
        Dispatcher.UIThread.RunJobs();
    }
}
#endif
