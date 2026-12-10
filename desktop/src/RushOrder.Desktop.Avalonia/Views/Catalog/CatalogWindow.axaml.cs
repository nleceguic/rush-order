using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace RushOrder.Desktop.Avalonia.Views.Catalog;

public sealed partial class CatalogWindow : Window
{
    public CatalogWindow() => AvaloniaXamlLoader.Load(this);
}
