using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using RushOrder.Desktop.Avalonia.Controls;
using RushOrder.Desktop.Avalonia.Tests.Captures;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.Theme;

public class ThemeTests
{
    [AvaloniaFact]
    public void Every_text_and_icon_in_the_catalog_meets_AA_contrast_on_what_is_behind_it()
    {
        var (window, _) = CatalogHost.Show();
        var failures = new List<string>();
        var checkedPairs = 0;

        foreach (var visual in window.GetVisualDescendants().Where(Contrast.IsDrawn))
        {
            var (text, brush, fontSize, weight) = visual switch
            {
                TextBlock t => (t.Text, t.Foreground, t.FontSize, t.FontWeight),
                TextPresenter p => (p.Text, p.Foreground, p.FontSize, p.FontWeight),
                Icon i when i.Data is not null => ("icon", i.Foreground, 0, FontWeight.Normal),
                _ => (null, null, 0d, FontWeight.Normal),
            };
            if (string.IsNullOrWhiteSpace(text) || brush is null) continue;

            var background = Contrast.BackgroundOf(visual);
            var foreground = Contrast.Over(brush, visual, background);
            var ratio = Contrast.Ratio(foreground, background);
            // AA: 4.5 for body text, 3 for large text (24 px, or 18.66 px bold) and for icons.
            var large = fontSize >= 24 || (fontSize >= 18.66 && weight >= FontWeight.Bold);
            var minimum = visual is Icon || large ? 3.0 : 4.5;
            checkedPairs++;
            if (ratio < minimum)
            {
                failures.Add($"'{text}' {foreground} on {background}: {ratio:F2} < {minimum} ({Path(visual)})");
            }
        }

        Assert.True(checkedPairs > 150, $"Only {checkedPairs} texts were checked; is the catalog rendering?");
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [AvaloniaFact]
    public void Every_control_people_press_in_the_catalog_is_at_least_44_px_high()
    {
        var (window, _) = CatalogHost.Show();

        var tooSmall = window.GetVisualDescendants().OfType<Control>()
            .Where(c => c is Button or ToggleButton or ListBoxItem or ComboBox or TextBox or ToggleSwitch)
            .Where(c => c.IsEffectivelyVisible && c.Bounds.Height < 44)
            .Select(c => $"{Path(c)} is {c.Bounds.Height} px")
            .ToList();

        Assert.True(tooSmall.Count == 0, string.Join(Environment.NewLine, tooSmall));
    }

    [AvaloniaFact]
    public void Large_buttons_are_56_px_and_icon_buttons_are_square()
    {
        var large = Show(new Button { Content = "Marcar listo", Classes = { "primary", "large" }, VerticalAlignment = VerticalAlignment.Top });
        var icon = Show(new IconButton { Icon = Geometry.Parse("M0 0L24 24"), [AutomationProperties.NameProperty] = "Buscar", VerticalAlignment = VerticalAlignment.Top });

        Assert.Equal(56, large.Bounds.Height);
        Assert.Equal(new Size(44, 44), icon.Bounds.Size);
        Assert.Equal("Buscar", ToolTip.GetTip(icon));
    }

    [AvaloniaFact]
    public void An_icon_button_without_an_accessible_name_refuses_to_load()
    {
        var window = new Window { Content = new IconButton { Icon = Geometry.Parse("M0 0L24 24") } };

        Assert.Throws<InvalidOperationException>(() =>
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
        });
    }

    [AvaloniaFact]
    public void Text_defaults_to_Inter_and_the_mono_class_uses_JetBrains_Mono_with_tabular_figures()
    {
        var plain = new TextBlock { Text = "Pedidos" };
        var mono = new TextBlock { Text = "19:42", Classes = { "mono" } };
        Show(new StackPanel { Children = { plain, mono } });

        Assert.Equal("Inter", plain.FontFamily.FamilyNames[0]);
        Assert.Equal("JetBrains Mono", mono.FontFamily.FamilyNames[0]);
        Assert.Contains(mono.FontFeatures!, f => f.Tag == "tnum" && f.Value == 1);
    }

    [AvaloniaFact]
    public void Every_icon_is_a_valid_geometry_on_the_24_px_grid()
    {
        var icons = IconKeys().ToList();

        Assert.NotEmpty(icons);
        foreach (var key in icons)
        {
            var geometry = Assert.IsAssignableFrom<Geometry>(Application.Current!.FindResource(key));
            var bounds = geometry.Bounds;
            Assert.True(bounds.Width > 0 || bounds.Height > 0, $"{key} is empty");
            Assert.True(bounds.X >= 0 && bounds.Y >= 0 && bounds.Right <= 24 && bounds.Bottom <= 24,
                $"{key} spills off the 24 px grid: {bounds}");
        }
    }

    [AvaloniaFact]
    public void Each_state_has_its_own_label_and_a_custom_text_replaces_it()
    {
        var labels = Enum.GetValues<StatusKind>().Select(StatusBadge.LabelFor).ToList();
        var badge = new StatusBadge { Kind = StatusKind.Late };

        Assert.Equal(labels.Count, labels.Distinct().Count());
        Assert.Equal("Retraso", badge.Label);
        badge.Text = "Retraso · 12 min";
        Assert.Equal("Retraso · 12 min", badge.Label);
        badge.Kind = StatusKind.Ready;
        Assert.Equal("Retraso · 12 min", badge.Label);
        Assert.True(((IPseudoClasses)badge.Classes).Contains(":ready"));
    }

    private static T Show<T>(T control) where T : Control
    {
        new Window { Content = control }.Show();
        Dispatcher.UIThread.RunJobs();
        return control;
    }

    // Icons.axaml is the only place keys starting with "Icon" are declared.
    private static IEnumerable<string> IconKeys()
    {
        var dictionary = (ResourceDictionary)AvaloniaXamlLoaderHelper.Load("avares://RushOrder.Desktop.Avalonia/Styles/Icons.axaml");
        return dictionary.Keys.OfType<string>().Where(k => k.StartsWith("Icon", StringComparison.Ordinal));
    }

    private static string Path(Visual visual) =>
        string.Join(" > ", visual.GetSelfAndVisualAncestors().Take(5).Reverse()
            .Select(v => v is Control { Name: { Length: > 0 } name } ? $"{v.GetType().Name}#{name}" : v.GetType().Name));
}

internal static class AvaloniaXamlLoaderHelper
{
    public static object Load(string uri) => global::Avalonia.Markup.Xaml.AvaloniaXamlLoader.Load(new Uri(uri));
}
