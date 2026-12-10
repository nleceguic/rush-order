using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace RushOrder.Desktop.Avalonia.ViewModels.Shell;

public static class IconConverters
{
    /// <summary>Looks up an icon geometry of Styles/Icons.axaml by its key.</summary>
    public static readonly IValueConverter ByKey =
        new FuncValueConverter<string?, Geometry?>(key =>
            key is not null && Application.Current?.TryFindResource(key, out var value) == true ? value as Geometry : null);
}
