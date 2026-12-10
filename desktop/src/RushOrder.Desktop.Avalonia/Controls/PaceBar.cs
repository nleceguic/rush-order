using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace RushOrder.Desktop.Avalonia.Controls;

/// <summary>How much of the kitchen target the average uses: green while well inside it, amber in
/// its last quarter, all red once past it. The figure and the target are written beside it, so
/// the colour is never the only way to read it.</summary>
public sealed class PaceBar : Control
{
    private const double Warning = 0.75;

    public static readonly StyledProperty<double> ValueProperty =
        AvaloniaProperty.Register<PaceBar, double>(nameof(Value));

    public static readonly StyledProperty<double> TargetProperty =
        AvaloniaProperty.Register<PaceBar, double>(nameof(Target));

    static PaceBar() => AffectsRender<PaceBar>(ValueProperty, TargetProperty);

    public PaceBar() => Height = 8;

    public double Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double Target { get => GetValue(TargetProperty); set => SetValue(TargetProperty, value); }

    public override void Render(DrawingContext context)
    {
        var track = new RoundedRect(new Rect(Bounds.Size), Bounds.Height / 2);
        context.DrawRectangle(Brush("DarkSurfaceHoverBrush"), null, track);
        if (Target <= 0 || Value <= 0) return;

        var share = Math.Min(1, Value / Target);
        using (context.PushClip(track))
        {
            if (Value > Target)
            {
                context.FillRectangle(Brush("StateDangerDotBrush")!, new Rect(0, 0, Bounds.Width, Bounds.Height));
                return;
            }

            var green = Math.Min(share, Warning) * Bounds.Width;
            context.FillRectangle(Brush("StateOkDotBrush")!, new Rect(0, 0, green, Bounds.Height));
            if (share > Warning)
                context.FillRectangle(Brush("StateCookingFgBrush")!, new Rect(green, 0, share * Bounds.Width - green, Bounds.Height));
        }
    }

    private IBrush? Brush(string key) => this.TryFindResource(key, out var value) ? value as IBrush : null;
}
