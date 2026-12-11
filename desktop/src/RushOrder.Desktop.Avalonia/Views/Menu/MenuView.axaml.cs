using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.VisualTree;
using RushOrder.Desktop.Avalonia.ViewModels.Menu;

namespace RushOrder.Desktop.Avalonia.Views.Menu;

/// <summary>Typing a stock in the table and dragging a category up or down the list.</summary>
public partial class MenuView : UserControl
{
    // A press that moves less than this is a click.
    private const double DragThreshold = 8;

    private readonly ListBox _categories;
    private CategoryRowViewModel? _pressed;
    private double _pressedAt;
    private bool _dragging;

    public MenuView()
    {
        AvaloniaXamlLoader.Load(this);
        _categories = this.FindControl<ListBox>("CategoryList")!;
        _categories.AddHandler(PointerPressedEvent, OnCategoryPressed, RoutingStrategies.Tunnel);
        _categories.AddHandler(PointerMovedEvent, OnCategoryMoved, RoutingStrategies.Tunnel);
        _categories.AddHandler(PointerReleasedEvent, (_, e) => EndDrag(e.Pointer), RoutingStrategies.Tunnel);
        // Starting to drag takes the pointer from the row, which says so too.
        _categories.AddHandler(PointerCaptureLostEvent, (_, e) =>
        {
            if (ReferenceEquals(e.Source, _categories)) EndDrag(null);
        });

        var table = this.FindControl<ListBox>("ProductTable")!;
        table.AddHandler(LostFocusEvent, OnStockLostFocus);
        table.AddHandler(KeyDownEvent, OnStockKeyDown, RoutingStrategies.Tunnel);
    }

    private MenuViewModel? ViewModel => DataContext as MenuViewModel;

    // ── Stock ────────────────────────────────────────────────────────────────

    private static ProductRowViewModel? StockRow(object? source)
    {
        // The box's own parts, such as its text, raise these events too.
        var box = source as TextBox ?? (source as Visual)?.FindAncestorOfType<TextBox>();
        return box is not null && box.Classes.Contains("stock") ? box.DataContext as ProductRowViewModel : null;
    }

    private void OnStockLostFocus(object? sender, RoutedEventArgs e)
    {
        if (StockRow(e.Source) is { } row) _ = ViewModel?.CommitStockAsync(row);
    }

    private void OnStockKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Escape) || StockRow(e.Source) is not { } row) return;
        if (e.Key == Key.Escape) row.ResetStock();
        else _ = ViewModel?.CommitStockAsync(row);
        e.Handled = true;
    }

    // ── Dragging a category ──────────────────────────────────────────────────

    private void OnCategoryPressed(object? sender, PointerPressedEventArgs e)
    {
        // A finger drags the list itself; it has the buttons below.
        if (e.Pointer.Type != PointerType.Mouse || !e.GetCurrentPoint(_categories).Properties.IsLeftButtonPressed) return;
        _pressed = (e.Source as StyledElement)?.DataContext as CategoryRowViewModel;
        _pressedAt = e.GetPosition(_categories).Y;
    }

    private void OnCategoryMoved(object? sender, PointerEventArgs e)
    {
        if (_pressed is not { } category || ViewModel is not { } vm) return;
        var y = e.GetPosition(_categories).Y;
        if (!_dragging)
        {
            if (Math.Abs(y - _pressedAt) < DragThreshold) return;
            _dragging = true;
            e.Pointer.Capture(_categories);
        }
        if (IndexAt(y) is { } index) vm.DragCategory(category, index);
        e.Handled = true;
    }

    private int? IndexAt(double y)
    {
        for (var i = 0; i < _categories.ItemCount; i++)
        {
            if (_categories.ContainerFromIndex(i) is not { } row) continue;
            if (row.TranslatePoint(default, _categories) is not { } top) continue;
            if (y >= top.Y && y < top.Y + row.Bounds.Height) return i;
        }
        return null;
    }

    private void EndDrag(IPointer? pointer)
    {
        var dragged = _dragging;
        _pressed = null;
        _dragging = false;
        if (!dragged) return;
        pointer?.Capture(null);
        _ = ViewModel?.DropCategoryAsync();
    }
}
