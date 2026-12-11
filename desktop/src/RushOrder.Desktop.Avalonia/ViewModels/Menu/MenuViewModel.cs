using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RushOrder.Desktop.Avalonia.Navigation;
using RushOrder.Desktop.Avalonia.Photos;
using RushOrder.Desktop.Avalonia.ViewModels.Home;
using RushOrder.Desktop.Avalonia.ViewModels.Shell;
using RushOrder.Desktop.Core.Hubs;
using RushOrder.Desktop.Core.Menu;
using RushOrder.Desktop.Core.Realtime;
using RushOrder.Desktop.Core.Session;

namespace RushOrder.Desktop.Avalonia.ViewModels.Menu;

/// <summary>The Carta screen: the categories, the dishes of one of them and the panel that edits a
/// dish. Availability and stock are changed in the table itself. Hub events reload it while it is
/// on show; a slower periodic refresh catches anything the hub missed.</summary>
public sealed partial class MenuViewModel : WidgetViewModelBase, INavigationTarget, IDisposable
{
    public static readonly TimeSpan FallbackRefresh = TimeSpan.FromSeconds(30);

    private readonly MenuApiClient _menu;
    private readonly PhotoLoader _photos;
    private readonly SessionState _session;
    private readonly RealtimeService _realtime;
    private readonly INavigationService _nav;
    private readonly ITimer _fallback;

    // The whole menu, in its own order.
    private readonly List<ProductRowViewModel> _all = [];
    private Guid? _category;
    private Guid? _pendingProduct;
    private bool _loaded;
    private bool _syncing;
    private bool _reordering;
    private bool _disposed;

    [ObservableProperty] private string _summary = "";
    [ObservableProperty] private string? _actionError;
    [ObservableProperty] private string? _emptyText;
    [ObservableProperty] private string _hideLabel = "Ocultar";
    [ObservableProperty] private string _query = "";
    [ObservableProperty] private bool _onlySoldOut;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(MoveUpCommand), nameof(MoveDownCommand), nameof(RenameCategoryCommand), nameof(ToggleHiddenCommand))]
    private CategoryRowViewModel? _selectedCategory;

    public ObservableCollection<CategoryRowViewModel> Categories { get; } = [];

    /// <summary>The dishes on show: a category's, or those that match from the whole menu.</summary>
    public ObservableCollection<ProductRowViewModel> Products { get; } = [];

    public ProductEditorViewModel Editor { get; }
    public CategoryDialogViewModel CategoryDialog { get; }
    public ConfirmDialogViewModel Confirm { get; } = new();

    private bool IsFiltering => OnlySoldOut || Needle.Length > 0;

    private string Needle => HomeFormat.Fold((Query ?? "").Trim());

    public MenuViewModel(
        MenuApiClient menu, PhotoLoader photos, SessionState session, RealtimeService realtime, TimeProvider time,
        INavigationService nav)
    {
        _menu = menu;
        _photos = photos;
        _session = session;
        _realtime = realtime;
        _nav = nav;

        Editor = new ProductEditorViewModel(menu, photos);
        CategoryDialog = new CategoryDialogViewModel(SaveCategoryAsync);
        Editor.Changed += OnEditorChanged;
        Editor.Saved += OnEditorSaved;
        Editor.PropertyChanged += OnEditorPropertyChanged;

        _realtime.MenuChanged += OnMenuChanged;
        _realtime.ProductAvailabilityChanged += OnProductAvailabilityChanged;
        _realtime.OrderReceived += OnOrderReceived;

        _fallback = time.CreateTimer(_ => Post(RefreshIfShown), null, FallbackRefresh, FallbackRefresh);
        _ = RefreshAsync();
    }

    /// <param name="parameter">A dish to open, or nothing.</param>
    public void OnNavigatedTo(object? parameter)
    {
        if (parameter is Guid productId) _pendingProduct = productId;
        if (_loaded) _ = RefreshAsync();
    }

    protected override async Task LoadAsync()
    {
        BeginLoad();
        var restaurantId = _session.CurrentRestaurant?.Id;
        var categoriesTask = _menu.GetCategoriesAsync(restaurantId);
        var productsTask = _menu.GetAllProductsAsync(restaurantId);
        var (categories, products) = (await categoriesTask, await productsTask);
        if (_disposed) return;
        if ((categories.Error ?? products.Error) is { } error)
        {
            ShowFailure(error);
            return;
        }

        Apply(categories.Value!, products.Value!);
        _loaded = true;
        ShowReady();
        OpenPendingProduct();
    }

    private void Apply(IReadOnlyList<CategoryDto> categories, IReadOnlyList<ProductSummaryDto> products)
    {
        var ordered = categories.OrderBy(c => c.SortOrder).ToList();
        var names = ordered.ToDictionary(c => c.Id, c => c.Name);

        var rows = _all.ToDictionary(r => r.Id);
        _all.Clear();
        foreach (var product in products.OrderBy(p => p.SortOrder))
        {
            if (rows.TryGetValue(product.Id, out var row)) row.Update(product);
            else row = new ProductRowViewModel(product, SetAvailableAsync, _photos);
            row.CategoryName = names.GetValueOrDefault(product.CategoryId, "");
            row.IsEdited = row.Id == Editor.ProductId;
            _all.Add(row);
        }

        // A category being dragged stays where the hand has it.
        if (!_reordering)
        {
            _syncing = true;
            CollectionSync.Sync(Categories, ordered, c => c.Id, r => r.Id,
                c => new CategoryRowViewModel(c), (r, c) => r.Update(c));
            _syncing = false;
        }
        foreach (var category in Categories) category.Count = _all.Count(r => r.CategoryId == category.Id);
        Editor.SetCategories([.. ordered.Select(c => new CategoryChoice(c.Id, c.Name))]);

        if (Categories.All(c => c.Id != _category)) _category = Categories.FirstOrDefault()?.Id;
        NewProductCommand.NotifyCanExecuteChanged();
        UpdateSummary();
        ShowProducts();
    }

    private void UpdateSummary()
    {
        var soldOut = _all.Count(r => !r.IsAvailable);
        Summary = soldOut switch
        {
            0 => MenuFormat.Dishes(_all.Count),
            1 => $"{MenuFormat.Dishes(_all.Count)} · 1 agotado",
            _ => $"{MenuFormat.Dishes(_all.Count)} · {soldOut} agotados",
        };
    }

    private void ShowProducts()
    {
        var needle = Needle;
        var shown = _all
            .Where(r => IsFiltering || r.CategoryId == _category)
            .Where(r => !OnlySoldOut || !r.IsAvailable)
            .Where(r => needle.Length == 0 || HomeFormat.Fold(r.Name).Contains(needle))
            .ToList();

        CollectionSync.Sync(Products, shown, r => r.Id, r => r.Id, r => r, (_, _) => { });
        foreach (var row in shown)
        {
            row.ShowsCategory = IsFiltering;
            _ = row.LoadPhotoAsync();
        }
        EmptyText = shown.Count > 0 ? null
            : needle.Length > 0 ? "Ningún plato coincide."
            : OnlySoldOut ? "No hay platos agotados."
            : Categories.Count == 0 ? "Crea una categoría para empezar la carta."
            : "Esta categoría no tiene platos.";

        // While the whole menu is searched, no category is the one on show.
        _syncing = true;
        SelectedCategory = IsFiltering ? null : Categories.FirstOrDefault(c => c.Id == _category);
        _syncing = false;
        UpdateCategoryActions();
    }

    private void UpdateCategoryActions()
    {
        HideLabel = SelectedCategory is { IsHidden: true } ? "Mostrar" : "Ocultar";
        MoveUpCommand.NotifyCanExecuteChanged();
        MoveDownCommand.NotifyCanExecuteChanged();
    }

    partial void OnQueryChanged(string value) => ShowProducts();

    partial void OnOnlySoldOutChanged(bool value) => ShowProducts();

    // The list lets go of its selection while its items move.
    partial void OnSelectedCategoryChanged(CategoryRowViewModel? value)
    {
        if (_syncing || value is null) return;
        ShowCategory(value.Id);
    }

    /// <summary>Leaves the search, so the category's dishes are the ones on show.</summary>
    private void ShowCategory(Guid id)
    {
        _category = id;
        Query = "";
        OnlySoldOut = false;
        ShowProducts();
    }

    [RelayCommand]
    private void DismissError() => ActionError = null;

    // ── Dishes, in the table ─────────────────────────────────────────────────

    private async Task SetAvailableAsync(ProductRowViewModel row, bool isAvailable)
    {
        ActionError = null;
        // Lets the switch finish its own change, so that it can be turned back.
        await Task.Yield();
        if (isAvailable && row.StockQuantity is 0)
        {
            row.ApplyAvailability(false);
            ActionError = $"{row.Name} no tiene stock. Escribe cuántos quedan y volverá a la carta.";
            return;
        }

        row.IsBusy = true;
        var result = await _menu.SetAvailabilityAsync(row.Id, isAvailable);
        row.IsBusy = false;
        row.ApplyAvailability(result.IsSuccess ? result.Value : !isAvailable);
        if (result.Error is { } error) ActionError = $"{row.Name}: {MenuFormat.Explain(error)}";
        UpdateSummary();
        await RefreshAsync();
    }

    /// <summary>Sends the stock typed in a row; called when staff leave the box or press Enter.</summary>
    public async Task CommitStockAsync(ProductRowViewModel row)
    {
        if (row.IsBusy || row.StockText == MenuFormat.Stock(row.StockQuantity)) return;
        ActionError = null;
        if (!MenuFormat.TryParseStock(row.StockText, out var quantity))
        {
            row.ResetStock();
            ActionError = $"{row.Name}: el stock es un número entero. Deja el hueco vacío para no controlarlo.";
            return;
        }
        if (quantity == row.StockQuantity)
        {
            row.ResetStock();
            return;
        }

        row.IsBusy = true;
        var result = await _menu.SetStockAsync(row.Id, quantity);
        row.IsBusy = false;
        if (result.Error is { } error)
        {
            row.ResetStock();
            ActionError = $"{row.Name}: {MenuFormat.Explain(error)}";
            return;
        }
        row.ApplyStock(result.Value!.CurrentQuantity);
        row.ResetStock();
        row.ApplyAvailability(result.Value.IsAvailable);
        UpdateSummary();
        await RefreshAsync();
    }

    // ── Dishes, in the panel ─────────────────────────────────────────────────

    private bool CanNewProduct => Categories.Count > 0;

    [RelayCommand(CanExecute = nameof(CanNewProduct))]
    private void NewProduct() => UnlessUnsaved(() =>
    {
        if (_category is { } category) Editor.ShowNew(category);
    });

    [RelayCommand]
    private void EditProduct(ProductRowViewModel row)
    {
        if (Editor.ProductId == row.Id) return;
        UnlessUnsaved(() => Editor.Show(row.Id, row.Name));
    }

    [RelayCommand]
    private void CloseEditor() => UnlessUnsaved(Editor.Close);

    [RelayCommand]
    private void DuplicateProduct()
    {
        if (Editor.ProductId is not { } id || Row(id) is not { } row) return;
        UnlessUnsaved(() => _ = DuplicateAsync(row));
    }

    private async Task DuplicateAsync(ProductRowViewModel row)
    {
        const string suffix = " (copia)";
        ActionError = null;
        var name = row.Name.Length + suffix.Length > ProductEditorViewModel.MaxName
            ? row.Name[..(ProductEditorViewModel.MaxName - suffix.Length)] : row.Name;
        var result = await _menu.DuplicateProductAsync(row.Id, name + suffix);
        if (result.Error is { } error)
        {
            ActionError = $"{row.Name}: {MenuFormat.Explain(error)}";
            return;
        }
        Editor.Show(result.Value, name + suffix);
        await RefreshAsync();
    }

    [RelayCommand]
    private void DeleteProduct()
    {
        if (Editor.ProductId is not { } id || Row(id) is not { } row) return;
        Confirm.Show(
            $"¿Eliminar «{row.Name}»?",
            "Desaparece de la carta para siempre. Los pedidos que ya lo llevan no cambian. "
            + "Si solo se ha acabado, márcalo como agotado.",
            "Eliminar plato",
            async () =>
            {
                var result = await _menu.DeleteProductAsync(id);
                if (result.Error is { } error) return MenuFormat.Explain(error);
                if (Editor.ProductId == id) Editor.Close();
                await RefreshAsync();
                return null;
            });
    }

    /// <summary>Goes on at once, or asks first when the panel holds changes nobody saved.</summary>
    private void UnlessUnsaved(Action go)
    {
        // What is being saved is not for closing.
        if (Editor.IsSaving) return;
        if (!Editor.IsDirty)
        {
            go();
            return;
        }
        Confirm.Show(
            "¿Descartar los cambios?", $"«{Editor.Title}» tiene cambios sin guardar.", "Descartar cambios",
            () =>
            {
                Editor.Close();
                go();
                return Task.FromResult<string?>(null);
            });
    }

    private void OpenPendingProduct()
    {
        if (_pendingProduct is not { } id) return;
        _pendingProduct = null;
        if (Row(id) is not { } row) return;
        ShowCategory(row.CategoryId);
        EditProduct(row);
    }

    private ProductRowViewModel? Row(Guid id) => _all.FirstOrDefault(r => r.Id == id);

    private void OnEditorChanged() => _ = RefreshAsync();

    private void OnEditorSaved(Guid category)
    {
        if (IsFiltering || _category == category) return;
        _category = category;
        ShowProducts();
    }

    private void OnEditorPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ProductEditorViewModel.ProductId)) return;
        foreach (var row in _all) row.IsEdited = row.Id == Editor.ProductId;
    }

    // ── Categories ───────────────────────────────────────────────────────────

    [RelayCommand]
    private void NewCategory() => CategoryDialog.ShowNew();

    private bool HasCategory => SelectedCategory is not null;

    [RelayCommand(CanExecute = nameof(HasCategory))]
    private void RenameCategory() => CategoryDialog.ShowRename(SelectedCategory!);

    [RelayCommand(CanExecute = nameof(HasCategory))]
    private async Task ToggleHidden()
    {
        var category = SelectedCategory!;
        ActionError = null;
        var result = await _menu.SetCategoryHiddenAsync(category.Id, !category.IsHidden);
        if (result.Error is { } error) ActionError = $"{category.Name}: {MenuFormat.Explain(error)}";
        await RefreshAsync();
    }

    private async Task<string?> SaveCategoryAsync(Guid? id, string name)
    {
        if (id is { } existing)
        {
            var rename = await _menu.RenameCategoryAsync(existing, name);
            if (rename.Error is { } renameError) return MenuFormat.Explain(renameError);
            await RefreshAsync();
            return null;
        }

        if (_session.CurrentRestaurant?.Id is not { } restaurantId) return "Este terminal no tiene restaurante.";
        var create = await _menu.CreateCategoryAsync(restaurantId, name, Categories.Count);
        if (create.Error is { } createError) return MenuFormat.Explain(createError);
        await RefreshAsync();
        ShowCategory(create.Value);
        return null;
    }

    private int SelectedIndex => SelectedCategory is null ? -1 : Categories.IndexOf(SelectedCategory);

    private bool CanMoveUp => SelectedIndex > 0;

    private bool CanMoveDown => SelectedIndex >= 0 && SelectedIndex < Categories.Count - 1;

    [RelayCommand(CanExecute = nameof(CanMoveUp))]
    private Task MoveUp() => MoveSelectedAsync(-1);

    [RelayCommand(CanExecute = nameof(CanMoveDown))]
    private Task MoveDown() => MoveSelectedAsync(1);

    private Task MoveSelectedAsync(int step)
    {
        DragCategory(SelectedCategory!, SelectedIndex + step);
        return DropCategoryAsync();
    }

    /// <summary>Moves a category on screen only, while it is dragged.</summary>
    public void DragCategory(CategoryRowViewModel category, int index)
    {
        var from = Categories.IndexOf(category);
        if (from < 0 || index < 0 || index >= Categories.Count || index == from) return;
        _reordering = true;
        var selected = SelectedCategory;
        _syncing = true;
        Categories.Move(from, index);
        SelectedCategory = selected;
        _syncing = false;
        UpdateCategoryActions();
    }

    /// <summary>Saves the order on screen; the API's comes back if it cannot.</summary>
    public async Task DropCategoryAsync()
    {
        if (!_reordering) return;
        ActionError = null;
        var result = await _menu.ReorderCategoriesAsync([.. Categories.Select(c => c.Id)]);
        _reordering = false;
        if (result.Error is { } error) ActionError = $"No se ha guardado el orden. {MenuFormat.Explain(error)}";
        await RefreshAsync();
    }

    // ── Real time ────────────────────────────────────────────────────────────

    // Hub events arrive on pool threads; internal so tests can raise them: the hub is not connected there.
    internal Task OnMenuChanged(string _) => OnUi(RefreshIfShown);

    internal Task OnProductAvailabilityChanged(string _, bool __) => OnUi(RefreshIfShown);

    // An order takes from the stock of its dishes.
    internal Task OnOrderReceived(OrderReceivedPayload _) => OnUi(() =>
    {
        if (_all.Any(r => r.StockQuantity is not null)) RefreshIfShown();
    });

    // Coming back to the screen reads the menu again.
    private void RefreshIfShown()
    {
        if (_nav.CurrentRoute == Routes.Menu) _ = RefreshAsync();
    }

    private Task OnUi(Action action)
    {
        Post(action);
        return Task.CompletedTask;
    }

    private void Post(Action action)
    {
        if (!_disposed) Dispatcher.UIThread.Post(() => { if (!_disposed) action(); });
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _realtime.MenuChanged -= OnMenuChanged;
        _realtime.ProductAvailabilityChanged -= OnProductAvailabilityChanged;
        _realtime.OrderReceived -= OnOrderReceived;
        _fallback.Dispose();
    }
}
