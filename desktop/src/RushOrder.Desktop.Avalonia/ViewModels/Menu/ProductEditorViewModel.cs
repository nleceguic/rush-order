using System.Collections.ObjectModel;
using System.Text.Json;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RushOrder.Desktop.Avalonia.Photos;
using RushOrder.Desktop.Avalonia.ViewModels.Orders;
using RushOrder.Desktop.Core.Menu;

namespace RushOrder.Desktop.Avalonia.ViewModels.Menu;

/// <summary>The side panel that writes a new dish or changes one. Nothing reaches the API until
/// staff save; a save that stops halfway can be repeated without doing its first steps twice.</summary>
public sealed partial class ProductEditorViewModel : WidgetViewModelBase
{
    public const int MaxName = 200;
    public const int MaxDescription = 1000;
    public const int MaxGroups = 10;
    private const int PhotoWidth = 440;

    private readonly MenuApiClient _menu;
    private readonly PhotoLoader _photos;

    private Guid? _id;
    private Guid? _wantedCategory;
    private string _original = "";
    private string _originalOptions = "";
    private string _photoUrl = "";
    // Chosen here and not uploaded yet.
    private byte[]? _newPhoto;

    [ObservableProperty] private bool _isOpen;
    [ObservableProperty] private string _title = "";
    [ObservableProperty] private bool _isExisting;
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _description = "";
    [ObservableProperty] private string _priceText = "";
    [ObservableProperty] private CategoryChoice? _selectedCategory;
    [ObservableProperty] private Bitmap? _photo;
    [ObservableProperty] private bool _hasPhoto;
    [ObservableProperty] private string? _photoError;
    [ObservableProperty] private string? _error;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private bool _isSaving;

    public ObservableCollection<CategoryChoice> Categories { get; } = [];
    public ObservableCollection<CheckChoice> Tags { get; } = [];
    public ObservableCollection<CheckChoice> Allergens { get; } = [];
    public ObservableCollection<OptionGroupEditViewModel> Groups { get; } = [];

    /// <summary>The dish being changed; null for a new one.</summary>
    public Guid? ProductId => IsOpen ? _id : null;

    /// <summary>Whether closing now would lose something.</summary>
    public bool IsDirty => IsOpen && State == WidgetLoadState.Ready && Snapshot() != _original;

    /// <summary>The menu may have changed on the API.</summary>
    public event Action? Changed;

    /// <summary>All of it is saved; carries the dish's category.</summary>
    public event Action<Guid>? Saved;

    public ProductEditorViewModel(MenuApiClient menu, PhotoLoader photos)
    {
        _menu = menu;
        _photos = photos;
        Groups.CollectionChanged += (_, _) => AddGroupCommand.NotifyCanExecuteChanged();
    }

    public void ShowNew(Guid categoryId)
    {
        Start(null, "Nuevo plato");
        _wantedCategory = categoryId;
        Fill(null);
        ShowReady();
    }

    public void Show(Guid productId, string name)
    {
        Start(productId, name);
        State = WidgetLoadState.Loading;
        _ = RefreshAsync();
    }

    private void Start(Guid? id, string title)
    {
        _id = id;
        Title = title;
        IsExisting = id is not null;
        Error = null;
        IsOpen = true;
        OnPropertyChanged(nameof(ProductId));
    }

    public void Close()
    {
        IsOpen = false;
        OnPropertyChanged(nameof(ProductId));
    }

    /// <summary>Follows the menu's categories without touching the one picked.</summary>
    public void SetCategories(IReadOnlyList<CategoryChoice> categories)
    {
        if (Categories.SequenceEqual(categories)) return;
        // Refilling the list makes the box drop its choice; that is not a change staff made.
        var picked = SelectedCategory?.Id;
        var wasDirty = IsDirty;
        Categories.Clear();
        foreach (var category in categories) Categories.Add(category);
        SelectedCategory = Categories.FirstOrDefault(c => c.Id == picked);
        if (!wasDirty) _original = Snapshot();
    }

    protected override async Task LoadAsync()
    {
        if (_id is not { } id)
        {
            ShowReady();
            return;
        }

        var result = await _menu.GetProductAsync(id);
        // Another dish was opened meanwhile, and it loads next.
        if (id != _id) return;
        if (result.Error is { } error)
        {
            ShowFailure(error);
            return;
        }
        Fill(result.Value!);
        ShowReady();
    }

    private void Fill(ProductDetailDto? product)
    {
        Name = product?.Name ?? "";
        Description = product?.Description ?? "";
        PriceText = product is null ? "" : MenuFormat.Amount(product.Price);
        var category = product?.CategoryId ?? _wantedCategory;
        SelectedCategory = Categories.FirstOrDefault(c => c.Id == category);

        Replace(Tags, CheckChoice.ForTags(product?.Tags ?? []));
        Replace(Allergens, CheckChoice.ForAllergens(product?.Allergens ?? []));
        Replace(Groups, (product?.OptionGroups ?? []).Select(g => new OptionGroupEditViewModel(g, RemoveGroup)));

        _newPhoto = null;
        _photoUrl = product?.ImageUrl ?? "";
        Photo = null;
        PhotoError = null;
        HasPhoto = _photoUrl.Length > 0;
        _ = LoadPhotoAsync();

        _original = Snapshot();
        _originalOptions = OptionsSnapshot();
    }

    private static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> source)
    {
        var items = source.ToList();
        target.Clear();
        foreach (var item in items) target.Add(item);
    }

    // ── Photo ────────────────────────────────────────────────────────────────

    private async Task LoadPhotoAsync()
    {
        var url = _photoUrl;
        if (url.Length == 0) return;
        var photo = await _photos.LoadAsync(url, PhotoWidth);
        if (url != _photoUrl || _newPhoto is not null) return;
        Photo = photo;
        if (photo is null) PhotoError = "No se ha podido cargar la foto.";
    }

    /// <summary>Shows the photo picked from the disk; saving uploads it.</summary>
    public void PickPhoto(byte[] content)
    {
        PhotoError = content.Length > MenuFormat.MaxPhotoBytes ? MenuFormat.PhotoTooLarge
            : MenuFormat.IsPhoto(content) ? null
            : MenuFormat.PhotoUnsupported;
        if (PhotoError is not null) return;

        try
        {
            Photo = PhotoLoader.Decode(content, PhotoWidth);
        }
        catch (Exception)
        {
            // The first bytes promise an image and the rest is not one.
            PhotoError = MenuFormat.PhotoUnsupported;
            return;
        }
        _newPhoto = content;
        HasPhoto = true;
    }

    /// <summary>The file picked could not be read.</summary>
    public void ShowPhotoUnreadable() => PhotoError = "No se ha podido leer el archivo.";

    [RelayCommand]
    private void RemovePhoto()
    {
        _newPhoto = null;
        _photoUrl = "";
        Photo = null;
        PhotoError = null;
        HasPhoto = false;
    }

    // ── Options ──────────────────────────────────────────────────────────────

    private bool CanAddGroup => Groups.Count < MaxGroups;

    [RelayCommand(CanExecute = nameof(CanAddGroup))]
    private void AddGroup() => Groups.Add(new OptionGroupEditViewModel(null, RemoveGroup));

    private void RemoveGroup(OptionGroupEditViewModel group) => Groups.Remove(group);

    // ── Saving ───────────────────────────────────────────────────────────────

    private bool CanSave => !IsSaving;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task Save()
    {
        Error = Problem();
        if (Error is not null || SelectedCategory is not { } category) return;

        IsSaving = true;
        Error = await SendAsync(category.Id);
        IsSaving = false;

        if (Error is null) Close();
        Changed?.Invoke();
        if (Error is null) Saved?.Invoke(category.Id);
    }

    private string? Problem()
    {
        if (string.IsNullOrWhiteSpace(Name)) return "Escribe el nombre del plato.";
        if (OrderFormat.ParseAmount(PriceText) is not > 0) return "Escribe un precio mayor que cero, como 12,50.";
        if (SelectedCategory is null) return "Elige una categoría.";
        return Groups.Select(g => g.Problem()).FirstOrDefault(p => p is not null);
    }

    private async Task<string?> SendAsync(Guid categoryId)
    {
        if (_newPhoto is { } photo)
        {
            var upload = await _menu.UploadImageAsync(photo);
            if (upload.Error is { } uploadError) return $"No se ha subido la foto. {MenuFormat.Explain(uploadError)}";
            _photoUrl = upload.Value!;
            _newPhoto = null;
        }

        var product = new ProductInput(
            categoryId, Name.Trim(), (Description ?? "").Trim(), OrderFormat.ParseAmount(PriceText)!.Value, _photoUrl,
            [.. Allergens.Where(a => a.IsChecked).Select(a => a.Value)],
            [.. Tags.Where(t => t.IsChecked).Select(t => t.Value)]);

        if (_id is { } existing)
        {
            var update = await _menu.UpdateProductAsync(existing, product);
            if (update.Error is { } updateError) return MenuFormat.Explain(updateError);
        }
        else
        {
            var create = await _menu.CreateProductAsync(product);
            if (create.Error is { } createError)
            {
                return OrderFormat.IsUncertain(createError)
                    ? MenuFormat.Explain(createError) + " Mira si el plato ya está en la carta antes de guardarlo otra vez."
                    : MenuFormat.Explain(createError);
            }
            // From here on saving again changes this dish instead of creating another.
            _id = create.Value;
            IsExisting = true;
            OnPropertyChanged(nameof(ProductId));
        }

        if (OptionsSnapshot() != _originalOptions)
        {
            var options = await _menu.SetOptionsAsync(_id!.Value, [.. Groups.Select(g => g.ToInput())]);
            if (options.Error is { } optionsError)
                return $"El plato está guardado, pero sus opciones no. {MenuFormat.Explain(optionsError)}";
        }
        return null;
    }

    // Everything staff can change, as text: equal texts mean there is nothing to lose.
    private string Snapshot() => JsonSerializer.Serialize(new
    {
        Name, Description, PriceText, Category = SelectedCategory?.Id, _photoUrl, HasNewPhoto = _newPhoto is not null,
        Tags = Tags.Where(t => t.IsChecked).Select(t => t.Value),
        Allergens = Allergens.Where(a => a.IsChecked).Select(a => a.Value),
        Options = OptionsSnapshot(),
    });

    private string OptionsSnapshot() => JsonSerializer.Serialize(Groups.Select(g => new
    {
        g.Id, g.Name, g.IsRequired, g.IsMultiple, g.MaxText,
        Options = g.Options.Select(o => new { o.Id, o.Name, o.SupplementText, o.IsAvailable }),
    }));
}
