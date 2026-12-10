using Avalonia.Controls;
using Avalonia.Threading;
using RushOrder.Desktop.Avalonia.Views.Catalog;

namespace RushOrder.Desktop.Avalonia.Tests.Captures;

internal static class CatalogHost
{
    /// <summary>The catalog at the mockup's 1440 px width, tall enough to lay out in full.</summary>
    public static (Window Window, CatalogView View) Show()
    {
        var view = new CatalogView();
        var window = new Window { Width = 1440, Height = 4200, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, view);
    }

    public static readonly string[] Sections =
    [
        "SectionHeader",
        "SectionTokens",
        "SectionStates",
        "SectionButtons",
        "SectionFields",
        "SectionSelection",
        "SectionSurfaces",
        "SectionTable",
        "SectionBlocks",
        "SectionDialog",
    ];
}
