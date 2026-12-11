using Avalonia.Data.Converters;
using Avalonia.Media;
using RushOrder.Desktop.Avalonia.ViewModels.Home;

namespace RushOrder.Desktop.Avalonia.ViewModels.Kitchen;

public static class KitchenConverters
{
    /// <summary>The colour of a ticket's outline and clock.</summary>
    public static readonly IValueConverter Foreground =
        new FuncValueConverter<WaitLevel, IBrush?>(level => TrendConverters.Resource(level switch
        {
            WaitLevel.Late => "StateDangerDotBrush",
            WaitLevel.Warning => "StateCookingFgBrush",
            _ => "StateOkDotBrush",
        }));

    /// <summary>The fill of a ticket's header.</summary>
    public static readonly IValueConverter Background =
        new FuncValueConverter<WaitLevel, IBrush?>(level => TrendConverters.Resource(level switch
        {
            WaitLevel.Late => "StateLateBgBrush",
            WaitLevel.Warning => "StateCookingBgBrush",
            _ => "StateReadyBgBrush",
        }));
}
