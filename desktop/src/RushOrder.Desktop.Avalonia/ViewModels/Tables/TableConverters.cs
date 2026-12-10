using Avalonia.Data.Converters;
using Avalonia.Media;
using RushOrder.Desktop.Avalonia.Controls;
using RushOrder.Desktop.Avalonia.ViewModels.Home;

namespace RushOrder.Desktop.Avalonia.ViewModels.Tables;

public static class TableConverters
{
    /// <summary>The state's colour: outline, number and legend border.</summary>
    public static readonly IValueConverter Foreground =
        new FuncValueConverter<StatusKind, IBrush?>(kind => TrendConverters.Resource($"State{kind}FgBrush"));

    /// <summary>The state's tinted fill.</summary>
    public static readonly IValueConverter Background =
        new FuncValueConverter<StatusKind, IBrush?>(kind => TrendConverters.Resource($"State{kind}BgBrush"));
}
