using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace RushOrder.Desktop.Avalonia.Views.Orders;

public partial class OrderDetailDialog : UserControl
{
    public OrderDetailDialog() => AvaloniaXamlLoader.Load(this);
}
