using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace RushOrder.Desktop.Avalonia.ViewModels.Shell;

public static class ConnectivityIndicatorConverters
{
    public static readonly IValueConverter DotBrush =
        new FuncValueConverter<ConnectivityIndicator, IBrush?>(indicator => Resource(indicator switch
        {
            ConnectivityIndicator.Online => "StateOkDotBrush",
            ConnectivityIndicator.Offline => "StateDangerDotBrush",
            _ => "StateCookingFgBrush",
        }));

    private static IBrush? Resource(string key) =>
        Application.Current?.TryFindResource(key, out var value) == true ? value as IBrush : null;
}
