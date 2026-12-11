using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RushOrder.Desktop.Core.Printing;
using RushOrder.Desktop.Core.Tables;

namespace RushOrder.Desktop.Avalonia.ViewModels.Orders;

public sealed record ChargeMode(BillSplitMode Mode, string Label)
{
    public override string ToString() => Label;
}

/// <param name="Percent">Null for an amount typed by hand.</param>
public sealed record TipOption(decimal? Percent, string Label)
{
    public override string ToString() => Label;
}

public sealed record QuickAmount(decimal Amount)
{
    public string Label => Amount.ToString("C0", AppCulture.Spanish);
}

public sealed partial class ChargeLineViewModel : ObservableObject
{
    private readonly Action _changed;

    public BillLineDto Line { get; }
    public string Name => Line.Quantity > 1 ? $"{Line.Quantity}× {Line.Name}" : Line.Name;
    public string Price => OrderFormat.Money(Line.LineTotal);
    public bool IsPayable => Line.State == BillLineState.Unpaid;
    public string Detail => Line.State switch
    {
        BillLineState.Paid => "Pagado",
        BillLineState.Reserved => "Pagándose desde el móvil",
        _ => string.Join(" · ", Line.Modifiers),
    };
    public bool HasDetail => Detail.Length > 0;

    [ObservableProperty] private bool _isChosen;

    public ChargeLineViewModel(BillLineDto line, Action changed)
    {
        Line = line;
        _changed = changed;
    }

    partial void OnIsChosenChanged(bool value) => _changed();
}

/// <summary>Charging the bill of a table: everything, an equal share or some dishes, with an
/// optional tip, in cash or by card. The API works out every amount again and refuses the charge
/// if it differs from the one shown here.</summary>
public sealed partial class ChargeDialogViewModel : WidgetViewModelBase
{
    public const int MinParts = 2;
    public const int MaxParts = 12;
    public const decimal MaxTip = 500m;
    private static readonly decimal[] Banknotes = [5, 10, 20, 50, 100, 200];
    private static readonly TipOption NoTip = new(0m, "Sin propina");

    private readonly TablesApiClient _tables;
    private readonly TicketPrinter _printer;
    private readonly Func<Guid, int> _unservedRounds;
    private Guid? _ticketPayment;
    private bool _ticketPrinted;
    private Guid _tableId;
    private TableBillDto? _bill;
    // The charge being sent and its id: pressing the button again after a lost answer sends the
    // same one, so the table is never charged twice.
    private TillPaymentRequest? _attempt;
    private decimal _amount;
    private decimal? _tip;
    private decimal? _received;

    [ObservableProperty] private bool _isOpen;
    [ObservableProperty] private string _title = "";
    [ObservableProperty] private string _totalText = "";
    [ObservableProperty] private string _baseText = "";
    [ObservableProperty] private string _taxLabel = "";
    [ObservableProperty] private string _taxText = "";
    [ObservableProperty] private string? _paidText;
    [ObservableProperty] private string? _reservedText;
    [ObservableProperty] private string? _warning;
    [ObservableProperty] private string? _error;
    [ObservableProperty] private string? _partMessage;

    /// <summary>How the last ticket went.</summary>
    [ObservableProperty] private string? _ticketMessage;

    /// <summary>The last charge has a ticket.</summary>
    [ObservableProperty] private bool _hasTicket;

    [ObservableProperty] private bool _canPrintTicket;
    [ObservableProperty] private string _printLabel = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PrintTicketCommand), nameof(OpenTicketCommand))]
    private bool _isPrinting;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEqual), nameof(IsByDish))]
    private ChargeMode? _selectedMode;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LessPartsCommand), nameof(MorePartsCommand))]
    private int _parts = MinParts;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LessPartsCommand), nameof(MorePartsCommand))]
    private bool _partsLocked;

    [ObservableProperty] private string _shareText = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCustomTip))]
    private TipOption? _selectedTip = NoTip;

    [ObservableProperty] private string _tipInput = "";
    [ObservableProperty] private string? _tipError;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCard))]
    private bool _isCash = true;

    [ObservableProperty] private string _receivedInput = "";
    [ObservableProperty] private string _changeText = "";
    [ObservableProperty] private bool _isShort;

    [ObservableProperty] private string _confirmLabel = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    private bool _isBusy;

    [ObservableProperty] private bool _isDone;
    [ObservableProperty] private string _doneText = "";
    [ObservableProperty] private string? _doneChange;

    public ObservableCollection<ChargeMode> Modes { get; } = [];
    public ObservableCollection<ChargeLineViewModel> Lines { get; } = [];
    public ObservableCollection<QuickAmount> QuickAmounts { get; } = [];
    public IReadOnlyList<TipOption> Tips { get; } =
        [NoTip, new(0.05m, "5 %"), new(0.10m, "10 %"), new(null, "Otra")];

    public bool IsEqual => SelectedMode?.Mode == BillSplitMode.Equal;
    public bool IsByDish => SelectedMode?.Mode == BillSplitMode.Items;
    public bool IsCustomTip => SelectedTip is { Percent: null };

    public bool IsCard
    {
        get => !IsCash;
        set => IsCash = !value;
    }

    /// <summary>Money was taken, so the board has to follow.</summary>
    public event Action? Charged;

    /// <param name="unservedRounds">How many unpaid rounds of a table have not been served yet.</param>
    public ChargeDialogViewModel(TablesApiClient tables, TicketPrinter printer, Func<Guid, int> unservedRounds)
    {
        _tables = tables;
        _printer = printer;
        _unservedRounds = unservedRounds;
    }

    public void Show(Guid tableId)
    {
        _tableId = tableId;
        _bill = null;
        _attempt = null;
        Title = "Cobrar";
        Error = null;
        PartMessage = null;
        TicketMessage = null;
        _ticketPayment = null;
        HasTicket = CanPrintTicket = false;
        Warning = null;
        IsDone = false;
        IsCash = true;
        Parts = MinParts;
        SelectedMode = null;
        Lines.Clear();
        ResetPayment();
        State = WidgetLoadState.Loading;
        IsOpen = true;
        _ = RefreshAsync();
    }

    [RelayCommand]
    public void Close() => IsOpen = false;

    /// <summary>The board changed: a round may have been served.</summary>
    public void RoundsChanged()
    {
        if (!IsOpen || _bill is null) return;
        var rounds = _unservedRounds(_tableId);
        Warning = rounds switch
        {
            0 => null,
            1 => "Hay 1 ronda sin servir. Se cobra igual y sigue en el tablero hasta servirla.",
            _ => $"Hay {rounds} rondas sin servir. Se cobran igual y siguen en el tablero hasta servirlas.",
        };
    }

    protected override async Task LoadAsync()
    {
        var tableId = _tableId;
        BeginLoad();
        var result = await _tables.GetBillAsync(tableId);
        // Another table was opened meanwhile; its own load is already queued.
        if (tableId != _tableId) return;
        if (result.Error is { } error)
        {
            ShowFailure(error);
            return;
        }

        Apply(result.Value!);
        if (_bill!.Rounds == 0) ShowEmpty();
        else ShowReady();
    }

    private void Apply(TableBillDto bill)
    {
        _bill = bill;
        Title = $"Cobrar {bill.TableName}";
        TotalText = OrderFormat.Money(bill.Total);
        BaseText = OrderFormat.Money(bill.Total - bill.TaxAmount);
        TaxLabel = bill.TaxRate is { } rate ? $"IVA ({OrderFormat.Rate(rate)})" : "IVA";
        TaxText = OrderFormat.Money(bill.TaxAmount);
        PaidText = bill.Paid > 0 ? OrderFormat.Money(bill.Paid) : null;
        ReservedText = bill.Reserved > 0
            ? $"Un cliente está pagando {OrderFormat.Money(bill.Reserved)} desde el móvil."
            : null;

        var chosen = Lines.Where(l => l.IsChosen).Select(l => l.Line.OrderItemId).ToHashSet();
        Lines.Clear();
        foreach (var line in bill.Lines)
        {
            var item = new ChargeLineViewModel(line, Recalculate);
            item.IsChosen = item.IsPayable && chosen.Contains(line.OrderItemId);
            Lines.Add(item);
        }

        PartsLocked = bill.SplitParts is not null;
        if (bill.SplitParts is { } parts) Parts = parts;

        // Once part of the bill is split one way the rest follows, or is paid in one go.
        var current = SelectedMode?.Mode ?? bill.SplitMode ?? BillSplitMode.Full;
        Modes.Clear();
        Modes.Add(new ChargeMode(BillSplitMode.Full, bill.Paid > 0 ? "Lo que queda" : "Todo"));
        if (bill.SplitMode != BillSplitMode.Items) Modes.Add(new ChargeMode(BillSplitMode.Equal, "Partes iguales"));
        if (bill.SplitMode != BillSplitMode.Equal) Modes.Add(new ChargeMode(BillSplitMode.Items, "Por platos"));
        SelectedMode = Modes.FirstOrDefault(m => m.Mode == current) ?? Modes[0];

        RoundsChanged();
        Recalculate();
    }

    // ── Amounts ──────────────────────────────────────────────────────────────

    partial void OnSelectedModeChanged(ChargeMode? value) => Recalculate();
    partial void OnPartsChanged(int value) => Recalculate();
    partial void OnSelectedTipChanged(TipOption? value) => Recalculate();
    partial void OnTipInputChanged(string value) => Recalculate();
    partial void OnReceivedInputChanged(string value) => Recalculate();
    partial void OnIsCashChanged(bool value) => Recalculate();

    private void Recalculate()
    {
        if (_bill is not { } bill) return;

        _amount = SelectedMode?.Mode switch
        {
            // Charging everything while a phone is paying its part would take that part twice.
            BillSplitMode.Full when bill.Reserved == 0 => bill.Remaining,
            BillSplitMode.Equal => NextShare(bill, Parts),
            BillSplitMode.Items => ChosenDishes(bill),
            _ => 0,
        };
        ShareText = bill.EqualSharesTaken >= Parts
            ? $"Las {Parts} partes están pagadas o pagándose"
            : $"Parte {bill.EqualSharesTaken + 1} de {Parts}: {OrderFormat.Money(_amount)}";

        _tip = ReadTip();
        TipError = _tip is null ? "Escribe un importe, por ejemplo 2,50." : null;

        var charge = _amount + (_tip ?? 0);
        ConfirmLabel = IsBillOfNothing ? "Cerrar cuenta sin cobro" : $"Cobrar {OrderFormat.Money(charge)}";

        // Nothing typed means the guest handed over the exact amount.
        _received = ReceivedInput.Trim().Length == 0 ? charge : OrderFormat.ParseAmount(ReceivedInput);
        IsShort = _received is null || _received < charge;
        ChangeText = _received is null ? "Importe no válido"
            : IsShort ? $"Faltan {OrderFormat.Money(charge - _received.Value)}"
            : $"Cambio: {OrderFormat.Money(_received.Value - charge)}";

        var quick = Banknotes.Where(n => n > charge).Take(3).Select(n => new QuickAmount(n)).ToList();
        if (!QuickAmounts.SequenceEqual(quick))
        {
            QuickAmounts.Clear();
            foreach (var note in quick) QuickAmounts.Add(note);
        }
        ConfirmCommand.NotifyCanExecuteChanged();
    }

    private decimal? ReadTip()
    {
        if (SelectedTip?.Percent is { } percent)
            return Math.Round(_amount * percent, 2, MidpointRounding.AwayFromZero);
        if (!IsCustomTip || TipInput.Trim().Length == 0) return 0;
        return OrderFormat.ParseAmount(TipInput) is { } typed && typed <= MaxTip ? typed : null;
    }

    /// <summary>As the API splits it: rounded up to the cent, and the last one takes what is left.</summary>
    private static decimal NextShare(TableBillDto bill, int parts)
    {
        if (bill.EqualSharesTaken >= parts) return 0;
        var share = Math.Ceiling(bill.Total * 100 / parts) / 100;
        return bill.EqualSharesTaken == parts - 1 ? bill.Remaining : Math.Min(share, bill.Remaining);
    }

    /// <summary>The last dishes pay what is left, so a discount on the order still adds up.</summary>
    private decimal ChosenDishes(TableBillDto bill)
    {
        var chosen = Lines.Where(l => l.IsChosen).ToList();
        if (chosen.Count == 0) return 0;
        return chosen.Count == Lines.Count(l => l.IsPayable) && bill.Reserved == 0
            ? bill.Remaining
            : Math.Min(chosen.Sum(l => l.Line.LineTotal), bill.Remaining);
    }

    [RelayCommand(CanExecute = nameof(CanLessParts))]
    private void LessParts() => Parts--;

    private bool CanLessParts() => !PartsLocked && Parts > MinParts;

    [RelayCommand(CanExecute = nameof(CanMoreParts))]
    private void MoreParts() => Parts++;

    private bool CanMoreParts() => !PartsLocked && Parts < MaxParts;

    [RelayCommand]
    private void Receive(QuickAmount quick) => ReceivedInput = quick.Amount.ToString("0.##", AppCulture.Spanish);

    // ── Charging ─────────────────────────────────────────────────────────────

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private async Task Confirm()
    {
        var mode = SelectedMode!.Mode;
        var request = new TillPaymentRequest(
            Guid.Empty,
            mode,
            mode == BillSplitMode.Equal ? Parts : null,
            mode == BillSplitMode.Items ? [.. Lines.Where(l => l.IsChosen).Select(l => l.Line.OrderItemId)] : null,
            _tip!.Value,
            _amount,
            IsCash ? TillMethod.Cash : TillMethod.Card);
        if (_attempt is not { } attempt || !IsSameCharge(attempt, request))
            attempt = _attempt = request with { RequestId = Guid.NewGuid() };

        var change = IsCash ? _received - (_amount + _tip) : null;
        IsBusy = true;
        Error = null;
        PartMessage = null;
        var result = await _tables.TakePaymentAsync(_tableId, attempt);
        IsBusy = false;

        if (result.Error is { } error)
        {
            if (OrderFormat.IsUncertain(error))
            {
                Error = WidgetMessages.For(error) + " Vuelve a pulsar Cobrar: si ya se había guardado, no se cobra dos veces.";
                return;
            }
            _attempt = null;
            Error = OrderFormat.Explain(error);
            await RefreshAsync();
            return;
        }

        _attempt = null;
        var paid = result.Value!;
        TakeTicket(paid);
        var charged = OrderFormat.Money(paid.ChargedAmount);
        var changeText = change > 0 ? $"Cambio: {OrderFormat.Money(change.Value)}" : null;
        if (paid.IsSettled)
        {
            DoneText = paid.ChargedAmount == 0
                ? "Cuenta cerrada sin cobro. La mesa queda por limpiar."
                : $"{charged} {(attempt.Method == TillMethod.Cash ? "en efectivo" : "con tarjeta")}. La mesa queda por limpiar.";
            DoneChange = changeText;
            IsDone = true;
            Charged?.Invoke();
            return;
        }

        ResetPayment();
        foreach (var line in Lines) line.IsChosen = false;
        PartMessage = $"Cobrados {charged}." + (changeText is null ? "" : $" {changeText}.");
        Charged?.Invoke();
        await RefreshAsync();
    }

    // ── The ticket ───────────────────────────────────────────────────────────

    private void TakeTicket(TillPaymentDto paid)
    {
        _ticketPayment = paid.TicketNumber is null ? null : paid.PaymentId;
        _ticketPrinted = false;
        HasTicket = _ticketPayment is not null;
        CanPrintTicket = HasTicket && _printer.HasTicketPrinter;
        PrintLabel = "Imprimir ticket";
        TicketMessage = HasTicket || paid.ChargedAmount == 0 ? null
            : "Sin ticket: faltan los datos fiscales del restaurante. Se rellenan en Ajustes.";
        if (CanPrintTicket) PrintTicketCommand.Execute(null);
    }

    [RelayCommand(CanExecute = nameof(IsPrinterIdle))]
    private async Task PrintTicket()
    {
        if (_ticketPayment is not { } payment) return;
        IsPrinting = true;
        TicketMessage = "Imprimiendo el ticket…";
        var printed = await _printer.PrintReceiptAsync(payment, isCopy: _ticketPrinted);
        IsPrinting = false;
        // The next charge of the table has its own ticket by now.
        if (payment != _ticketPayment) return;

        TicketMessage = printed ? "Ticket impreso." : "No se ha podido imprimir el ticket. El cobro está guardado.";
        if (!printed) return;
        _ticketPrinted = true;
        PrintLabel = "Imprimir copia";
    }

    [RelayCommand(CanExecute = nameof(IsPrinterIdle))]
    private async Task OpenTicket()
    {
        if (_ticketPayment is not { } payment) return;
        IsPrinting = true;
        var opened = await _printer.OpenReceiptPdfAsync(payment);
        IsPrinting = false;
        if (!opened) TicketMessage = "No se ha podido abrir el PDF del ticket.";
    }

    private bool IsPrinterIdle() => !IsPrinting;

    // A discount can take the whole bill; it is closed without charging anything, and without a tip.
    private bool IsBillOfNothing => _bill is { Total: 0, Rounds: > 0 };

    private bool CanConfirm() =>
        !IsBusy && _bill is not null && _tip is not null && (!IsCash || !IsShort)
        && (_amount > 0 || (IsBillOfNothing && _tip == 0));

    private static bool IsSameCharge(TillPaymentRequest a, TillPaymentRequest b) =>
        a with { RequestId = Guid.Empty, OrderItemIds = null } == b with { OrderItemIds = null }
        && (a.OrderItemIds ?? []).SequenceEqual(b.OrderItemIds ?? []);

    private void ResetPayment()
    {
        SelectedTip = NoTip;
        TipInput = "";
        ReceivedInput = "";
    }
}
