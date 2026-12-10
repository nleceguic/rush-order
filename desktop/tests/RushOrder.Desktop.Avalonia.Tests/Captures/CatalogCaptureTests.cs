using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.Captures;

public class CatalogCaptureTests
{
    public static TheoryData<string> Sections => new(CatalogHost.Sections);

    [AvaloniaTheory]
    [MemberData(nameof(Sections))]
    public void Each_catalog_section_matches_its_reference_image(string section)
    {
        var (window, view) = CatalogHost.Show();
        var control = view.FindControl<Control>(section)
            ?? throw new InvalidOperationException($"The catalog has no section named {section}.");

        var frame = window.CaptureRenderedFrame()
            ?? throw new InvalidOperationException("The headless window rendered no frame.");
        var origin = control.TranslatePoint(new Point(0, 0), window)!.Value;
        var region = new PixelRect(
            (int)Math.Round(origin.X), (int)Math.Round(origin.Y),
            (int)Math.Ceiling(control.Bounds.Width), (int)Math.Ceiling(control.Bounds.Height));

        Assert.True(region.Bottom < window.Height, $"{section} runs past the capture window; make it taller.");
        CaptureAssert.Matches(frame, region, section);
    }
}
