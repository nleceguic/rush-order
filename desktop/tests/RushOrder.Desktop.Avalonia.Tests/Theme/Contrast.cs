using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace RushOrder.Desktop.Avalonia.Tests.Theme;

/// <summary>WCAG 2.x contrast between what a visual draws and what is painted behind it.</summary>
internal static class Contrast
{
    public static double Ratio(Color a, Color b)
    {
        var la = Luminance(a);
        var lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    /// <summary>The colour behind <paramref name="visual"/>, walking down the z-order: each
    /// ancestor, and in a panel the earlier siblings that cover it (templates often paint the
    /// fill on a Border beside the content rather than around it). Translucent layers are
    /// blended until an opaque one is reached.</summary>
    public static Color BackgroundOf(Visual visual)
    {
        var layers = new Stack<Color>();
        var area = new Rect(visual.Bounds.Size);
        var root = visual.GetVisualAncestors().LastOrDefault() ?? visual;
        var areaInRoot = visual.TranslatePoint(default, root) is { } origin ? new Rect(origin, area.Size) : area;

        bool Push(Visual layer)
        {
            if (PaintedBackground(layer) is not { } color) return false;
            var alpha = color.A / 255.0 * EffectiveOpacity(layer);
            layers.Push(Color.FromArgb((byte)Math.Round(alpha * 255), color.R, color.G, color.B));
            return layers.Peek().A == 255;
        }

        Visual child = visual;
        for (var parent = visual.GetVisualParent(); parent is not null; child = parent, parent = parent.GetVisualParent())
        {
            if (parent is Panel panel)
            {
                var below = panel.Children.TakeWhile(c => c != child).Reverse();
                foreach (var sibling in below.Where(s => s.IsEffectivelyVisible && Covers(s, areaInRoot, root)))
                {
                    if (Push(sibling)) return Flatten(layers);
                }
            }
            if (Push(parent)) return Flatten(layers);
        }
        return Flatten(layers);
    }

    private static bool Covers(Visual sibling, Rect areaInRoot, Visual root) =>
        sibling.TranslatePoint(default, root) is { } origin && new Rect(origin, sibling.Bounds.Size).Contains(areaInRoot);

    private static Color Flatten(Stack<Color> layers)
    {
        var result = Colors.Black;
        while (layers.Count > 0) result = Blend(layers.Pop(), result);
        return result;
    }

    /// <summary>The colour a brush paints over <paramref name="background"/> once the visual's
    /// own and inherited opacity are applied.</summary>
    public static Color Over(IBrush brush, Visual visual, Color background)
    {
        var color = Solid(brush) ?? throw new NotSupportedException($"{brush.GetType().Name} is not a solid colour.");
        var alpha = color.A / 255.0 * brush.Opacity * EffectiveOpacity(visual);
        return Blend(Color.FromArgb((byte)Math.Round(alpha * 255), color.R, color.G, color.B), background);
    }

    private static Color? PaintedBackground(Visual v) => v switch
    {
        Border b when b.Background is not null => Solid(b.Background),
        Panel p when p.Background is not null => Solid(p.Background),
        ContentPresenter c when c.Background is not null => Solid(c.Background),
        TopLevel t when t.Background is not null => Solid(t.Background),
        Shape s when s.Fill is not null => Solid(s.Fill),
        _ => null,
    };

    private static Color? Solid(IBrush brush) => brush is ISolidColorBrush s
        ? Color.FromArgb((byte)Math.Round(s.Color.A * s.Opacity), s.Color.R, s.Color.G, s.Color.B)
        : null;

    /// <summary>False for visuals faded out completely, such as the hidden half of a toggle
    /// switch's on/off labels: nothing of them reaches the screen.</summary>
    public static bool IsDrawn(Visual visual) => visual.IsEffectivelyVisible && EffectiveOpacity(visual) > 0;

    private static double EffectiveOpacity(Visual visual)
    {
        var opacity = 1.0;
        for (Visual? v = visual; v is not null; v = v.GetVisualParent()) opacity *= v.Opacity;
        return opacity;
    }

    private static Color Blend(Color top, Color bottom)
    {
        var a = top.A / 255.0;
        byte Mix(byte t, byte b) => (byte)Math.Round(t * a + b * (1 - a));
        return Color.FromRgb(Mix(top.R, bottom.R), Mix(top.G, bottom.G), Mix(top.B, bottom.B));
    }

    private static double Luminance(Color c)
    {
        static double Channel(byte v)
        {
            var s = v / 255.0;
            return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }
}
