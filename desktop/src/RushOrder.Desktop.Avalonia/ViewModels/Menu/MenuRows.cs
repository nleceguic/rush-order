using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using RushOrder.Desktop.Avalonia.Photos;
using RushOrder.Desktop.Avalonia.ViewModels.Orders;
using RushOrder.Desktop.Core.Menu;

namespace RushOrder.Desktop.Avalonia.ViewModels.Menu;

/// <summary>A category in the list on the left.</summary>
public sealed partial class CategoryRowViewModel : ObservableObject
{
    public Guid Id { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccessibleName))]
    private string _name = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccessibleName))]
    private bool _isHidden;

    [ObservableProperty] private int _count;

    public string AccessibleName => IsHidden ? $"{Name}, oculta" : Name;

    public CategoryRowViewModel(CategoryDto category)
    {
        Id = category.Id;
        Update(category);
    }

    public void Update(CategoryDto category)
    {
        Name = category.Name;
        IsHidden = category.IsHidden;
    }
}

/// <summary>A dish in the table. Its switch and its stock are edited in place; what is being typed
/// survives a refresh.</summary>
public sealed partial class ProductRowViewModel : ObservableObject
{
    private const int PhotoWidth = 96;

    private readonly Func<ProductRowViewModel, bool, Task> _setAvailable;
    private readonly PhotoLoader _photos;
    private string? _photoUrl;
    private bool _photoWanted;
    private bool _applying;

    public Guid Id { get; }
    public Guid CategoryId { get; private set; }
    public int? StockQuantity { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SwitchName), nameof(StockName), nameof(EditName))]
    private string _name = "";

    [ObservableProperty] private string _priceText = "";
    [ObservableProperty] private string _categoryName = "";
    [ObservableProperty] private IReadOnlyList<string> _tags = [];
    [ObservableProperty] private string _stockText = "";
    [ObservableProperty] private bool _isAvailable;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _isEdited;
    [ObservableProperty] private bool _showsCategory;
    [ObservableProperty] private Bitmap? _photo;

    public string SwitchName => $"Disponible: {Name}";
    public string StockName => $"Stock de {Name}";
    public string EditName => $"Editar {Name}";

    /// <param name="setAvailable">Called when staff flip the switch, with the new value.</param>
    public ProductRowViewModel(ProductSummaryDto product, Func<ProductRowViewModel, bool, Task> setAvailable, PhotoLoader photos)
    {
        Id = product.Id;
        _setAvailable = setAvailable;
        _photos = photos;
        Update(product);
    }

    public void Update(ProductSummaryDto product)
    {
        CategoryId = product.CategoryId;
        Name = product.Name;
        PriceText = OrderFormat.Money(product.Price);
        if (!Tags.SequenceEqual(product.Tags.Select(MenuFormat.TagLabel))) Tags = [.. product.Tags.Select(MenuFormat.TagLabel)];
        if (_photoUrl != product.ImageUrl)
        {
            _photoUrl = product.ImageUrl;
            _photoWanted = true;
            Photo = null;
        }
        // A change on its way to the API knows better than an answer that may be from before it.
        if (IsBusy) return;
        ApplyAvailability(product.IsAvailable);
        ApplyStock(product.StockTracking ? product.StockQuantity : null);
    }

    /// <summary>Shows what the API says, without sending it back.</summary>
    public void ApplyAvailability(bool isAvailable)
    {
        _applying = true;
        IsAvailable = isAvailable;
        _applying = false;
    }

    public void ApplyStock(int? quantity)
    {
        var typing = StockText != MenuFormat.Stock(StockQuantity);
        StockQuantity = quantity;
        if (!typing) ResetStock();
    }

    /// <summary>Puts back the stock the API has.</summary>
    public void ResetStock() => StockText = MenuFormat.Stock(StockQuantity);

    /// <summary>Reads the photo the first time the row is shown.</summary>
    public async Task LoadPhotoAsync()
    {
        if (!_photoWanted || _photoUrl is not { Length: > 0 } url) return;
        _photoWanted = false;
        var photo = await _photos.LoadAsync(url, PhotoWidth);
        if (url == _photoUrl) Photo = photo;
    }

    partial void OnIsAvailableChanged(bool value)
    {
        if (!_applying) _ = _setAvailable(this, value);
    }
}
