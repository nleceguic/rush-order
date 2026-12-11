using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RushOrder.Desktop.Avalonia.Controls;
using RushOrder.Desktop.Avalonia.ViewModels.Home;
using RushOrder.Desktop.Core.Orders;
using RushOrder.Desktop.Core.Printing;
using RushOrder.Desktop.Core.Session;

namespace RushOrder.Desktop.Avalonia.ViewModels.Orders;

public sealed record DetailLine(Guid Id, string Quantity, string Name, string Detail, string Price, bool CanRemove)
{
    public bool HasDetail => Detail.Length > 0;
    public string RemoveName => $"Quitar {Name}";
}

public sealed record HistoryStep(string Label, string Time);

/// <summary>One order in full: its dishes, editable while it is new, what it adds up to, when it
/// reached each state, and cancelling it.</summary>
public sealed partial class OrderDetailDialogViewModel : WidgetViewModelBase
{
    private readonly OrdersApiClient _orders;
    private readonly TicketPrinter _printer;
    private readonly TimeProvider _time;
    private readonly bool _mayCancel;
    private Guid _orderId;
    private OrderDetailDto? _order;

    [ObservableProperty] private bool _isOpen;
    [ObservableProperty] private string _title = "";
    [ObservableProperty] private string _meta = "";
    [ObservableProperty] private StatusKind _kind;
    [ObservableProperty] private string _stateLabel = "";
    [ObservableProperty] private bool _isPaid;
    [ObservableProperty] private string? _note;
    [ObservableProperty] private string? _cancellationText;
    [ObservableProperty] private string _baseText = "";
    [ObservableProperty] private string _taxText = "";
    [ObservableProperty] private string? _discountText;
    [ObservableProperty] private string _totalText = "";
    [ObservableProperty] private bool _historyUnavailable;
    [ObservableProperty] private string? _error;

    [ObservableProperty] private bool _canEdit;
    [ObservableProperty] private bool _canCancel;
    [ObservableProperty] private bool _canCharge;
    [ObservableProperty] private bool _canPrint;
    [ObservableProperty] private bool _isCancelling;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCancelCommand))]
    private string _reason = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RemoveCommand), nameof(ConfirmCancelCommand), nameof(PrintKitchenCommand))]
    private bool _isBusy;

    public ObservableCollection<DetailLine> Lines { get; } = [];
    public ObservableCollection<HistoryStep> History { get; } = [];

    /// <summary>The order changed here, so the board has to follow.</summary>
    public event Action? Changed;

    public event Action<OrderDetailDto>? AddDishesRequested;
    public event Action<OrderDetailDto>? ChargeRequested;

    public OrderDetailDialogViewModel(OrdersApiClient orders, TicketPrinter printer, SessionState session, TimeProvider time)
    {
        _orders = orders;
        _printer = printer;
        _time = time;
        _mayCancel = StaffRoles.Parse(session.CurrentUser?.Role) is StaffRole.Owner or StaffRole.Manager;
    }

    public void Show(Guid orderId)
    {
        _orderId = orderId;
        _order = null;
        Title = "Pedido";
        Meta = "";
        Error = null;
        Reason = "";
        IsCancelling = false;
        CanEdit = CanCancel = CanCharge = CanPrint = false;
        State = WidgetLoadState.Loading;
        IsOpen = true;
        _ = RefreshAsync();
    }

    [RelayCommand]
    public void Close() => IsOpen = false;

    protected override async Task LoadAsync()
    {
        var id = _orderId;
        BeginLoad();
        var orderTask = _orders.GetOrderAsync(id);
        var trackingTask = _orders.GetTrackingAsync(id);
        var (order, tracking) = (await orderTask, await trackingTask);
        // Another order was opened meanwhile; its own load is already queued.
        if (id != _orderId) return;
        if (order.Error is { } error)
        {
            ShowFailure(error);
            return;
        }

        Apply(order.Value!, tracking.IsSuccess ? tracking.Value!.History : null);
        ShowReady();
    }

    private void Apply(OrderDetailDto order, IReadOnlyList<OrderStatusStepDto>? history)
    {
        _order = order;
        var now = _time.GetLocalNow();
        IsPaid = order.PaidAt is not null;
        CanEdit = order.Status is OrderStatus.Pending or OrderStatus.Confirmed && !IsPaid;
        CanCancel = CanEdit && _mayCancel;
        CanCharge = !IsPaid && order.Status is not (OrderStatus.Paid or OrderStatus.Cancelled);
        CanPrint = _printer.HasKitchenPrinter && order.Status is OrderStatus.Preparing or OrderStatus.Ready or OrderStatus.Served;
        if (!CanCancel) IsCancelling = false;

        Title = order.TableName is { Length: > 0 } table ? table : "Pedido";
        var meta = new List<string> { order.OrderNumber, OrderFormat.Source(order.Source), When(order.CreatedAt, now) };
        if (order.WaiterName is { Length: > 0 } waiter) meta.Add(waiter);
        Meta = string.Join(" · ", meta);
        Kind = OrderFormat.Kind(order.Status);
        StateLabel = OrderFormat.StateLabel(order.Status);
        Note = string.IsNullOrWhiteSpace(order.Notes) ? null : order.Notes;
        CancellationText = order.CancellationReason is { Length: > 0 } why ? $"Motivo: {why}" : null;

        // The order cannot be left without dishes; cancelling it is another button.
        var removable = CanEdit && order.Items.Count > 1;
        Lines.Clear();
        foreach (var item in order.Items)
            Lines.Add(new DetailLine(item.Id, OrderFormat.Quantity(item.Quantity), item.Name,
                OrderFormat.LineDetail(item.Modifiers, item.Notes), OrderFormat.Money(item.LineTotal), removable));

        BaseText = OrderFormat.Money(order.Total - order.TipAmount - order.TaxAmount);
        TaxText = OrderFormat.Money(order.TaxAmount);
        DiscountText = order.DiscountAmount > 0 ? "−" + OrderFormat.Money(order.DiscountAmount) : null;
        TotalText = OrderFormat.Money(order.Total);

        History.Clear();
        foreach (var step in history ?? [])
            History.Add(new HistoryStep(OrderFormat.StepLabel(step.Status), When(step.ChangedAt, now)));
        HistoryUnavailable = history is null;
    }

    private static string When(DateTimeOffset at, DateTimeOffset now)
    {
        var local = at.ToOffset(now.Offset);
        return local.Date == now.Date ? HomeFormat.Clock(local) : local.ToString("d MMM, HH:mm", AppCulture.Spanish);
    }

    [RelayCommand]
    private void AddDishes()
    {
        if (_order is { } order) AddDishesRequested?.Invoke(order);
    }

    [RelayCommand]
    private void Charge()
    {
        if (_order is { } order) ChargeRequested?.Invoke(order);
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task Remove(DetailLine line)
    {
        IsBusy = true;
        Error = null;
        var result = await _orders.RemoveItemAsync(_orderId, line.Id);
        IsBusy = false;
        if (result.Error is { } error) Error = OrderFormat.Explain(error);
        Changed?.Invoke();
    }

    private bool IsIdle(DetailLine? _) => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanPrintKitchen))]
    private async Task PrintKitchen()
    {
        if (_order is not { } order) return;
        IsBusy = true;
        Error = null;
        if (!await _printer.PrintKitchenAsync(order.TableName ?? "", order.OrderNumber, order.Items, order.Notes))
            Error = "No se ha podido imprimir la comanda. Revisa la impresora.";
        IsBusy = false;
    }

    private bool CanPrintKitchen() => !IsBusy;

    [RelayCommand]
    private void StartCancel()
    {
        Error = null;
        Reason = "";
        IsCancelling = true;
    }

    [RelayCommand]
    private void KeepOrder() => IsCancelling = false;

    [RelayCommand(CanExecute = nameof(CanConfirmCancel))]
    private async Task ConfirmCancel()
    {
        IsBusy = true;
        Error = null;
        var result = await _orders.CancelAsync(_orderId, Reason.Trim());
        IsBusy = false;
        if (result.Error is { } error) Error = OrderFormat.Explain(error);
        else IsOpen = false;
        Changed?.Invoke();
    }

    private bool CanConfirmCancel() => !IsBusy && !string.IsNullOrWhiteSpace(Reason);
}
