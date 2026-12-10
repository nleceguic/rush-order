using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace RushOrder.Desktop.Avalonia.ViewModels.Home;

/// <summary>Which way a comparison went; Neutral when there is nothing to compare with.</summary>
public enum Trend { Neutral, Up, Down }

public static class TrendConverters
{
    public static readonly IValueConverter Brush = new FuncValueConverter<Trend, IBrush?>(trend => Resource(trend switch
    {
        Trend.Up => "StateReadyFgBrush",
        Trend.Down => "StateLateFgBrush",
        _ => "DarkTextMutedBrush",
    }));

    /// <summary>An order's time turns red once the kitchen is late with it.</summary>
    public static readonly IValueConverter LateBrush = new FuncValueConverter<bool, IBrush?>(late =>
        Resource(late ? "StateLateFgBrush" : "DarkTextSecondaryBrush"));

    internal static IBrush? Resource(string key) =>
        Application.Current?.TryFindResource(key, out var value) == true ? value as IBrush : null;
}
