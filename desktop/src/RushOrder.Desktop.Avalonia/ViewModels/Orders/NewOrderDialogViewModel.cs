using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RushOrder.Desktop.Avalonia.ViewModels.Home;
using RushOrder.Desktop.Avalonia.ViewModels.Tables;
using RushOrder.Desktop.Core.Menu;
using RushOrder.Desktop.Core.Offline;
using RushOrder.Desktop.Core.Orders;
using RushOrder.Desktop.Core.Results;

namespace RushOrder.Desktop.Avalonia.ViewModels.Orders;

/// <param name="NeedsOpening">Nobody sits there yet: the order seats the guests first.</param>
public sealed record TableOption(Guid Id, string Name, string State, int Capacity, bool NeedsOpening)
{
    public override string ToString() => $"{Name} · {State}";
}

public sealed record CategoryOption(Guid? Id, string Name)
{
    public override string ToString() => Name;
}

public sealed record ProductTile(Guid Id, string Name, string PriceText, bool IsAvailable)
{
    public string Detail => IsAvailable ? PriceText : "Agotado";
}

/// <summary>A dish about to be ordered.</summary>
public sealed partial class NewOrderLineViewModel : ObservableObject
{
    public const int MaxQuantity = 50;

    private readonly Guid _id = Guid.NewGuid();
    private readonly Guid _categoryId;
    private readonly IReadOnlyList<string> _optionNames;
    private readonly Action _changed;

    public Guid ProductId { get; }
    public string Name { get; }
    public string Options { get; }
    public bool HasOptions => Options.Length > 0;
    public IReadOnlyList<Guid> OptionIds { get; }
    public decimal UnitPrice { get; }
    public decimal Total => UnitPrice * Quantity;
    public string TotalText => OrderFormat.Money(Total);
    public string RemoveName => $"Quitar {Name}";
    public string LessName => $"Uno menos de {Name}";
    public string MoreName => $"Uno más de {Name}";
    public string NoteName => $"Nota para cocina de {Name}";

    [ObservableProperty] private string _note = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TotalText))]
    [NotifyCanExecuteChangedFor(nameof(LessCommand), nameof(MoreCommand))]
    private int _quantity = 1;

    public NewOrderLineViewModel(ProductDetailDto product, IReadOnlyList<ProductOptionDto> options, Action changed)
    {
        _changed = changed;
        ProductId = product.Id;
        Name = product.Name;
        OptionIds = [.. options.Select(o => o.Id)];
        _categoryId = product.CategoryId;
        _optionNames = [.. options.Select(o => o.Name)];
        Options = string.Join(" · ", _optionNames);
        UnitPrice = product.Price + options.Sum(o => o.Supplement);
    }

    partial void OnQuantityChanged(int value) => _changed();

    [RelayCommand(CanExecute = nameof(CanLess))]
    private void Less() => Quantity--;

    private bool CanLess() => Quantity > 1;

    [RelayCommand(CanExecute = nameof(CanMore))]
    private void More() => Quantity++;

    private bool CanMore() => Quantity < MaxQuantity;

    public NewOrderItem ToItem() =>
        new(ProductId, Quantity, NoteOrNull, OptionIds);

    public PendingLine ToLine() =>
        new(_id, ProductId, _categoryId, Name, Quantity, UnitPrice, _optionNames, OptionIds, NoteOrNull);

    private string? NoteOrNull => string.IsNullOrWhiteSpace(Note) ? null : Note.Trim();
}

/// <summary>Taking an order at a table, or adding dishes to one the kitchen does not have yet.</summary>
public sealed partial class NewOrderDialogViewModel : WidgetViewModelBase
{
    private static readonly CategoryOption WholeMenu = new(null, "Toda la carta");

    private readonly OrdersApiClient _orders;
    private readonly RestaurantGateway _gateway;
    private readonly Dictionary<Guid, ProductDetailDto> _details = [];
    private IReadOnlyList<ProductSummaryDto> _products = [];
    // Set when adding to an order instead of placing a new one.
    private Guid? _orderId;
    private Guid? _wantedTable;
    // Opened by this dialog: if placing the order then fails, the retry must not open it again.
    private Guid? _openedTable;
    // The order being sent and its id: sending it again after a lost answer never places it twice.
    private (Guid Id, string Order)? _attempt;

    [ObservableProperty] private bool _isOpen;
    [ObservableProperty] private string _title = "";
    [ObservableProperty] private string _confirmLabel = "";
    [ObservableProperty] private string? _error;
    [ObservableProperty] private string _query = "";
    [ObservableProperty] private string _notes = "";
    [ObservableProperty] private CategoryOption? _selectedCategory;
    [ObservableProperty] private bool _hasNoProducts;
    [ObservableProperty] private string _totalText = "";
    [ObservableProperty] private OptionPickerViewModel? _picker;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AsksForGuests))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    private TableOption? _selectedTable;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LessGuestsCommand), nameof(MoreGuestsCommand))]
    private int _guests = 1;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    private bool _isBusy;

    public ObservableCollection<TableOption> Tables { get; } = [];
    public ObservableCollection<CategoryOption> Categories { get; } = [];
    public ObservableCollection<ProductTile> Products { get; } = [];
    public ObservableCollection<NewOrderLineViewModel> Lines { get; } = [];

    public bool HasLines => Lines.Count > 0;
    public bool IsNewOrder => _orderId is null;
    public bool AsksForGuests => IsNewOrder && SelectedTable is { NeedsOpening: true } table && table.Id != _openedTable;

    /// <summary>Something may have reached the API, so the board has to follow.</summary>
    public event Action? Placed;

    public NewOrderDialogViewModel(OrdersApiClient orders, RestaurantGateway gateway)
    {
        _orders = orders;
        _gateway = gateway;
        Lines.CollectionChanged += (_, _) => OnLinesChanged();
    }

    /// <param name="tableId">The table it is for, or null to choose it here.</param>
    public void ShowNew(Guid? tableId)
    {
        _orderId = null;
        _wantedTable = tableId;
        Title = "Nuevo pedido";
        ConfirmLabel = "Enviar pedido";
        Start();
    }

    public void ShowAdd(Guid orderId, string orderNumber, string tableName)
    {
        _orderId = orderId;
        _wantedTable = null;
        Title = $"Añadir platos · {tableName} · {orderNumber}";
        ConfirmLabel = "Añadir al pedido";
        Start();
    }

    private void Start()
    {
        _openedTable = null;
        _attempt = null;
        _details.Clear();
        Picker = null;
        Error = null;
        Query = "";
        Notes = "";
        SelectedTable = null;
        Lines.Clear();
        OnPropertyChanged(nameof(IsNewOrder));
        OnPropertyChanged(nameof(AsksForGuests));
        OnLinesChanged();
        State = WidgetLoadState.Loading;
        IsOpen = true;
        _ = RefreshAsync();
    }

    [RelayCommand]
    public void Close() => IsOpen = false;

    protected override async Task LoadAsync()
    {
        BeginLoad();
        var categoriesTask = _gateway.GetCategoriesAsync();
        var productsTask = _gateway.GetProductsAsync();
        var tablesError = IsNewOrder ? await LoadTablesAsync() : null;
        var (categories, products) = (await categoriesTask, await productsTask);
        if ((tablesError ?? categories.Error ?? products.Error) is { } error)
        {
            ShowFailure(error);
            return;
        }

        var ordered = categories.Value!.OrderBy(c => c.SortOrder).ToList();
        var position = ordered.Select((c, i) => (c.Id, i)).ToDictionary(x => x.Id, x => x.i);
        _products = [.. products.Value!
            .OrderBy(p => position.GetValueOrDefault(p.CategoryId, int.MaxValue))
            .ThenBy(p => p.SortOrder)
            .ThenBy(p => p.Name)];
        Categories.Clear();
        Categories.Add(WholeMenu);
        foreach (var category in ordered) Categories.Add(new CategoryOption(category.Id, category.Name));
        SelectedCategory = WholeMenu;
        FilterProducts();
        ShowReady();
    }

    private async Task<ApiError?> LoadTablesAsync()
    {
        var result = await _gateway.GetFloorPlanAsync();
        if (result.Error is { } error) return error;

        var wanted = SelectedTable?.Id ?? _wantedTable;
        Tables.Clear();
        // Nobody can order at a table waiting to be cleaned.
        foreach (var t in result.Value!
                     .Where(t => t.Status != "Cleaning")
                     .OrderBy(t => t.Name, Comparer<string>.Create(TableFormat.CompareNames)))
            Tables.Add(new TableOption(t.Id, t.Name, TableFormat.Label(TableFormat.Kind(t.Status, t.BillRequested)),
                t.Capacity, t.Status is "Free" or "Reserved"));
        SelectedTable = Tables.FirstOrDefault(t => t.Id == wanted);
        if (wanted is not null && SelectedTable is null)
            Error = "Esa mesa está por limpiar. Elige otra o márcala limpia en Mesas.";
        return null;
    }

    partial void OnSelectedTableChanged(TableOption? value)
    {
        if (value is not null) Guests = Math.Clamp(value.Capacity, 1, OpenTableDialogViewModel.MaxGuests);
    }

    partial void OnQueryChanged(string value) => FilterProducts();

    partial void OnSelectedCategoryChanged(CategoryOption? value) => FilterProducts();

    private void FilterProducts()
    {
        var needle = HomeFormat.Fold(Query.Trim());
        // A search looks through the whole menu, whatever category is open.
        var found = _products.Where(p => needle.Length > 0
            ? HomeFormat.Fold(p.Name).Contains(needle)
            : SelectedCategory?.Id is not { } category || p.CategoryId == category);
        Products.Clear();
        foreach (var p in found) Products.Add(new ProductTile(p.Id, p.Name, OrderFormat.Money(p.Price), p.IsAvailable));
        HasNoProducts = Products.Count == 0;
    }

    private void OnLinesChanged()
    {
        TotalText = OrderFormat.Money(Lines.Sum(l => l.Total));
        OnPropertyChanged(nameof(HasLines));
        ConfirmCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanLessGuests))]
    private void LessGuests() => Guests--;

    private bool CanLessGuests() => Guests > 1;

    [RelayCommand(CanExecute = nameof(CanMoreGuests))]
    private void MoreGuests() => Guests++;

    private bool CanMoreGuests() => Guests < OpenTableDialogViewModel.MaxGuests;

    /// <summary>One more of a dish; one with options asks for them first.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task AddProduct(ProductTile tile)
    {
        if (!tile.IsAvailable) return;
        Error = null;
        if (!_details.TryGetValue(tile.Id, out var product))
        {
            var result = await _gateway.GetProductAsync(tile.Id);
            if (result.Error is { } error)
            {
                Error = OrderFormat.Explain(error);
                return;
            }
            if (!IsOpen) return;
            product = _details[tile.Id] = result.Value!;
        }

        if (product.OptionGroups.Count == 0)
        {
            AddLine(product, []);
            return;
        }

        Picker = new OptionPickerViewModel(product, options =>
        {
            Picker = null;
            AddLine(product, options);
        }, () => Picker = null);
    }

    private void AddLine(ProductDetailDto product, IReadOnlyList<ProductOptionDto> options)
    {
        var ids = options.Select(o => o.Id).ToList();
        var same = Lines.FirstOrDefault(l =>
            l.ProductId == product.Id && l.OptionIds.SequenceEqual(ids) && string.IsNullOrWhiteSpace(l.Note));
        if (same is null) Lines.Add(new NewOrderLineViewModel(product, options, OnLinesChanged));
        else if (same.Quantity < NewOrderLineViewModel.MaxQuantity) same.Quantity++;
    }

    [RelayCommand]
    private void RemoveLine(NewOrderLineViewModel line) => Lines.Remove(line);

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private async Task Confirm()
    {
        IsBusy = true;
        Error = null;
        var error = IsNewOrder ? await PlaceAsync() : await AddAsync();
        IsBusy = false;
        if (error is null) IsOpen = false;
        else Error = Explain(error);
        Placed?.Invoke();
    }

    private bool CanConfirm() => !IsBusy && Lines.Count > 0 && (!IsNewOrder || SelectedTable is not null);

    private string Explain(ApiError error)
    {
        if (OrderFormat.IsUncertain(error))
            return WidgetMessages.For(error) + (IsNewOrder
                ? " Vuelve a pulsar Enviar pedido: si ya había entrado, no se repite."
                : " Antes de repetir, mira en el tablero si ha entrado.");
        return error is { StatusCode: 422, Code: null }
            ? "Algún plato o la mesa ya no están disponibles. Revisa el pedido."
            : OrderFormat.Explain(error);
    }

    private async Task<ApiError?> PlaceAsync()
    {
        var table = SelectedTable!;
        if (AsksForGuests)
        {
            var opened = await _gateway.OpenTableAsync(table.Id, table.Name, Guests);
            if (opened.Error is { } error)
            {
                // Someone else seated the guests; with the new state the order can go in.
                if (error.Code == "table_not_free") await LoadTablesAsync();
                return error;
            }
            _openedTable = table.Id;
            OnPropertyChanged(nameof(AsksForGuests));
        }

        var notes = string.IsNullOrWhiteSpace(Notes) ? null : Notes.Trim();
        var order = new PendingOrder(table.Id, table.Name, [.. Lines.Select(l => l.ToLine())], notes);
        var written = JsonSerializer.Serialize(order);
        if (_attempt is not { } attempt || attempt.Order != written) _attempt = attempt = (Guid.NewGuid(), written);
        return (await _gateway.PlaceOrderAsync(attempt.Id, order)).Error;
    }

    private async Task<ApiError?> AddAsync()
    {
        // One request per dish: those already in leave the list, so a retry does not repeat them.
        foreach (var line in Lines.ToList())
        {
            var result = await _orders.AddItemAsync(_orderId!.Value, line.ToItem());
            if (result.Error is { } error) return error;
            Lines.Remove(line);
        }
        return null;
    }
}
