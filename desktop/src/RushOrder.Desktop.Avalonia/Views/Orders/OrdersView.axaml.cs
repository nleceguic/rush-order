using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace RushOrder.Desktop.Avalonia.Views.Orders;

public partial class OrdersView : UserControl
{
    private const double MinBoardWidth = 960;

    public OrdersView()
    {
        AvaloniaXamlLoader.Load(this);

        // Inside the scroll viewer the columns would grow to their widest card; they share the
        // visible width instead, and scroll only when they no longer fit in it.
        var board = this.FindControl<ScrollViewer>("Board")!;
        var columns = this.FindControl<ItemsControl>("BoardColumns")!;
        board.SizeChanged += (_, e) => columns.Width = Math.Max(MinBoardWidth, e.NewSize.Width);
    }
}
