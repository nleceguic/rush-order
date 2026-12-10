using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.VisualTree;
using RushOrder.Desktop.Avalonia.ViewModels.Tables;

namespace RushOrder.Desktop.Avalonia.Views.Tables;

/// <summary>Pointer and keyboard work on the floor plan: dragging and resizing tables in edit
/// mode, panning by dragging the empty floor, Ctrl + wheel to zoom and arrows between tables.</summary>
public partial class TablesView : UserControl
{
    private enum Drag { None, Pan, Move, Resize }

    private const double WheelZoomStep = 0.1;

    private readonly Panel _surface;
    private readonly ScrollViewer _scroll;
    private readonly ItemsControl _items;
    private readonly Border _frame;

    private Drag _drag;
    private TableItemViewModel? _dragged;
    private Point _start;
    private Rect _origin;
    private Vector _scrollOrigin;

    public TablesView()
    {
        AvaloniaXamlLoader.Load(this);
        _surface = this.FindControl<Panel>("PlanSurface")!;
        _scroll = this.FindControl<ScrollViewer>("PlanScroll")!;
        _items = this.FindControl<ItemsControl>("PlanItems")!;
        _frame = this.FindControl<Border>("PlanFrame")!;

        _surface.AddHandler(PointerPressedEvent, OnPointerPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        _surface.AddHandler(PointerMovedEvent, OnPointerMoved, RoutingStrategies.Tunnel);
        _surface.AddHandler(PointerReleasedEvent, OnPointerReleased, RoutingStrategies.Tunnel);
        _surface.AddHandler(PointerCaptureLostEvent, (_, _) => EndDrag(), RoutingStrategies.Bubble);
        _surface.AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        _scroll.AddHandler(PointerWheelChangedEvent, OnWheel, RoutingStrategies.Tunnel);
    }

    private TablesViewModel? ViewModel => DataContext as TablesViewModel;

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (ViewModel is not { } vm || !e.GetCurrentPoint(_surface).Properties.IsLeftButtonPressed) return;

        var table = (e.Source as StyledElement)?.DataContext as TableItemViewModel;
        if (table is null)
        {
            _drag = Drag.Pan;
            _start = e.GetPosition(_frame);
            _scrollOrigin = _scroll.Offset;
            e.Pointer.Capture(_surface);
            return;
        }

        // Outside edit mode a press on a table is the button's click: select it.
        if (!vm.IsEditing) return;

        if (!ReferenceEquals(vm.Selected, table)) vm.SelectCommand.Execute(table);
        _drag = IsResizeHandle(e.Source as Visual) ? Drag.Resize : Drag.Move;
        _dragged = table;
        _start = e.GetPosition(_surface);
        _origin = new Rect(table.X, table.Y, table.Width, table.Height);
        e.Pointer.Capture(_surface);
        e.Handled = true;
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        switch (_drag)
        {
            case Drag.Pan:
                var moved = e.GetPosition(_frame) - _start;
                _scroll.Offset = new Vector(
                    Math.Max(0, _scrollOrigin.X - moved.X), Math.Max(0, _scrollOrigin.Y - moved.Y));
                break;
            case Drag.Move when _dragged is { } table:
                var delta = e.GetPosition(_surface) - _start;
                table.MoveTo(_origin.X + delta.X, _origin.Y + delta.Y);
                break;
            case Drag.Resize when _dragged is { } table:
                var grow = e.GetPosition(_surface) - _start;
                table.ResizeTo(_origin.Width + grow.X, _origin.Height + grow.Y);
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_drag == Drag.None) return;
        e.Pointer.Capture(null);
        EndDrag();
    }

    private void EndDrag()
    {
        _drag = Drag.None;
        _dragged = null;
    }

    private static bool IsResizeHandle(Visual? visual)
    {
        for (var v = visual; v is not null and not Button; v = v.GetVisualParent())
            if (v is Control { Name: "ResizeHandle" }) return true;
        return false;
    }

    private void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        if (ViewModel is not { } vm || !e.KeyModifiers.HasFlag(KeyModifiers.Control)) return;
        vm.SetZoom(vm.Zoom + Math.Sign(e.Delta.Y) * WheelZoomStep);
        e.Handled = true;
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (ViewModel is not { } vm || e.Key is not (Key.Up or Key.Down or Key.Left or Key.Right)) return;

        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as StyledElement;
        var current = focused?.DataContext as TableItemViewModel ?? vm.Selected;
        if (vm.Neighbour(current, e.Key) is not { } next) return;

        FocusTable(next);
        e.Handled = true;
    }

    /// <summary>Moves keyboard focus to a table's button; Enter or Space then selects it.</summary>
    public void FocusTable(TableItemViewModel table)
    {
        if (_items.ContainerFromItem(table) is not ContentPresenter container) return;
        var button = container.GetVisualDescendants().OfType<Button>().FirstOrDefault();
        if (button is null) return;
        button.Focus(NavigationMethod.Directional);
        button.BringIntoView();
    }
}
