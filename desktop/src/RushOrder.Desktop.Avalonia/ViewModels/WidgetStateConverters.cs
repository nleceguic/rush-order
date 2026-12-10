using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace RushOrder.Desktop.Avalonia.ViewModels;

public static class WidgetStateConverters
{
    public static readonly IValueConverter IsLoading =
        new FuncValueConverter<WidgetLoadState, bool>(s => s == WidgetLoadState.Loading);
    public static readonly IValueConverter IsEmpty =
        new FuncValueConverter<WidgetLoadState, bool>(s => s == WidgetLoadState.Empty);
    public static readonly IValueConverter IsReady =
        new FuncValueConverter<WidgetLoadState, bool>(s => s == WidgetLoadState.Ready);
    public static readonly IValueConverter IsNotReady =
        new FuncValueConverter<WidgetLoadState, bool>(s => s != WidgetLoadState.Ready);
    public static readonly IValueConverter IsFailure =
        new FuncValueConverter<WidgetLoadState, bool>(s => s is WidgetLoadState.Error or WidgetLoadState.Offline);

    public static readonly IValueConverter IsNotFailure =
        new FuncValueConverter<WidgetLoadState, bool>(s => s is not (WidgetLoadState.Error or WidgetLoadState.Offline));

    public static readonly IValueConverter FailureTitle =
        new FuncValueConverter<WidgetLoadState, string>(s =>
            s == WidgetLoadState.Offline ? WidgetMessages.OfflineTitle : WidgetMessages.ErrorTitle);

    /// <summary>Offline is amber (it usually fixes itself), an error is red.</summary>
    public static readonly IValueConverter FailureDotBrush =
        new FuncValueConverter<WidgetLoadState, IBrush?>(s => Resource(
            s == WidgetLoadState.Offline ? "StateCookingFgBrush" : "StateDangerDotBrush"));

    private static IBrush? Resource(string key) =>
        Application.Current?.TryFindResource(key, out var value) == true ? value as IBrush : null;
}
