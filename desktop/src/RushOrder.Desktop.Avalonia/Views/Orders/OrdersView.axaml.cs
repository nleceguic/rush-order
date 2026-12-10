using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace RushOrder.Desktop.Avalonia.Views.Orders;

public partial class OrdersView : UserControl
{
    public OrdersView() => AvaloniaXamlLoader.Load(this);
}
