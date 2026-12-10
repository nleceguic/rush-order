using CommunityToolkit.Mvvm.ComponentModel;
using RushOrder.Desktop.Avalonia.Controls;
using RushOrder.Desktop.Core.Tables;

namespace RushOrder.Desktop.Avalonia.ViewModels.Tables;

/// <summary>One table on the floor plan. Its layout can change in edit mode before it is saved.</summary>
public sealed partial class TableItemViewModel : ObservableObject
{
    public const double SnapStep = 8;

    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _number = "";
    [ObservableProperty] private string? _zone;
    [ObservableProperty] private int _capacity;
    [ObservableProperty] private string _status = "Free";
    [ObservableProperty] private StatusKind _kind;
    [ObservableProperty] private string _stateLabel = "";
    [ObservableProperty] private string _detail = "";
    [ObservableProperty] private string _accessibleName = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Layer))] private bool _isSelected;
    [ObservableProperty] private int? _guestCount;
    [ObservableProperty] private DateTimeOffset? _occupiedSince;
    [ObservableProperty] private DateTimeOffset? _nextReservationAt;
    [ObservableProperty] private bool _billRequested;
    [ObservableProperty] private int _activeOrderCount;

    [ObservableProperty] private double _x;
    [ObservableProperty] private double _y;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(NumberWidth))] private double _width;
    [ObservableProperty] private double _height;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(NumberWidth))] private TableShape _shape;

    public Guid Id { get; }

    public bool IsRound => Shape == TableShape.Round;
    public bool IsSquare => Shape == TableShape.Square;
    public bool IsFree => Status == "Free";

    /// <summary>The selected table is drawn over its neighbours, or they could cover its resize handle.</summary>
    public int Layer => IsSelected ? 1 : 0;

    /// <summary>Room for the name inside the outline; a circle loses its corners.</summary>
    public double NumberWidth => (IsRound ? Width * 0.7 : Width) - 16;

    /// <summary>The saved layout, to tell an edit from what the API holds.</summary>
    private TableLayoutDto _saved = new(Guid.Empty, 0, 0, 0, 0, TableShape.Square);

    public TableItemViewModel(FloorPlanTableDto table, DateTimeOffset now)
    {
        Id = table.Id;
        Update(table, now, keepLayout: false);
    }

    public bool HasLayoutChanges => Layout() != _saved;

    public TableLayoutDto Layout() => new(Id, X, Y, Width, Height, Shape);

    public void Update(FloorPlanTableDto table, DateTimeOffset now, bool keepLayout)
    {
        Name = table.Name;
        Number = TableFormat.Number(table.Name);
        Zone = table.Zone;
        Capacity = table.Capacity;
        Status = table.Status;
        BillRequested = table.BillRequested;
        GuestCount = table.GuestCount;
        OccupiedSince = table.OccupiedSince;
        NextReservationAt = table.NextReservationAt;
        ActiveOrderCount = table.ActiveOrderCount;
        Kind = TableFormat.Kind(table.Status, table.BillRequested);
        StateLabel = TableFormat.Label(Kind);

        _saved = new TableLayoutDto(Id, table.PositionX ?? 0, table.PositionY ?? 0, table.Width, table.Height, table.Shape);
        if (!keepLayout) RevertLayout();
        Tick(now);
    }

    public void RevertLayout()
    {
        X = _saved.X;
        Y = _saved.Y;
        Width = _saved.Width;
        Height = _saved.Height;
        Shape = _saved.Shape;
        OnPropertyChanged(nameof(HasLayoutChanges));
    }

    public void MarkLayoutSaved()
    {
        _saved = Layout();
        OnPropertyChanged(nameof(HasLayoutChanges));
    }

    /// <summary>Moves the table, snapped to the grid and kept inside the plan.</summary>
    public void MoveTo(double x, double y)
    {
        X = Snap(Math.Max(0, x));
        Y = Snap(Math.Max(0, y));
        OnPropertyChanged(nameof(HasLayoutChanges));
    }

    public void ResizeTo(double width, double height)
    {
        Width = Math.Clamp(Snap(width), FloorPlanLimits.MinSize, FloorPlanLimits.MaxSize);
        Height = Math.Clamp(Snap(height), FloorPlanLimits.MinSize, FloorPlanLimits.MaxSize);
        OnPropertyChanged(nameof(HasLayoutChanges));
    }

    public void ToggleShape()
    {
        Shape = Shape == TableShape.Round ? TableShape.Square : TableShape.Round;
        OnPropertyChanged(nameof(HasLayoutChanges));
    }

    /// <summary>Rewrites the times shown on the table; called every minute.</summary>
    public void Tick(DateTimeOffset now)
    {
        Detail = Kind switch
        {
            StatusKind.Occupied or StatusKind.BillRequested when OccupiedSince is { } since =>
                TableFormat.Seated(now - since),
            StatusKind.Occupied or StatusKind.BillRequested when GuestCount is { } guests => TableFormat.Pax(guests),
            StatusKind.Booked when NextReservationAt is { } at => TableFormat.Clock(at.ToOffset(now.Offset)),
            StatusKind.Cleaning => "",
            _ => TableFormat.Pax(Capacity),
        };
        AccessibleName = Detail.Length == 0 ? $"{Name}, {StateLabel}" : $"{Name}, {StateLabel}, {Detail}";
    }

    partial void OnShapeChanged(TableShape value)
    {
        OnPropertyChanged(nameof(IsRound));
        OnPropertyChanged(nameof(IsSquare));
    }

    private static double Snap(double value) => Math.Round(value / SnapStep) * SnapStep;
}

/// <summary>The sizes the API accepts for a table.</summary>
public static class FloorPlanLimits
{
    public const double MinSize = 48;
    public const double MaxSize = 480;
}
