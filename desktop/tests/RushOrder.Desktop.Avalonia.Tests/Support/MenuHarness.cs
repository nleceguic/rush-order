using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using RushOrder.Desktop.Avalonia.ViewModels;
using RushOrder.Desktop.Avalonia.ViewModels.Menu;
using RushOrder.Desktop.Avalonia.ViewModels.Shell;

namespace RushOrder.Desktop.Avalonia.Tests.Support;

/// <summary>The menu screen over a menu with Entrantes (croquetas, gazpacho) and Postres (a flan that
/// is sold out). Changes are recorded, not applied: a test that wants the next read to differ
/// edits <see cref="Products"/> or <see cref="Categories"/>.</summary>
public sealed class MenuHarness : IDisposable
{
    public static readonly Guid Starters = Guid.Parse("60000000-0000-0000-0000-000000000001");
    public static readonly Guid Desserts = Guid.Parse("60000000-0000-0000-0000-000000000002");
    public static readonly Guid Croquetas = Guid.Parse("70000000-0000-0000-0000-000000000001");
    public static readonly Guid Gazpacho = Guid.Parse("70000000-0000-0000-0000-000000000002");
    public static readonly Guid Flan = Guid.Parse("70000000-0000-0000-0000-000000000003");
    public static readonly Guid Created = Guid.Parse("70000000-0000-0000-0000-000000000009");

    public const string CategoriesPath = "api/v1/menu/categories";
    public const string ProductsPath = "api/v1/menu/products";

    private readonly List<MenuViewModel> _screens = [];

    public TestServices Services { get; } = new TestServices().SignedInAs("Manager");
    public StubApi Api => Services.Api;

    public List<object> Categories { get; } = [Category(Starters, "Entrantes", 0), Category(Desserts, "Postres", 1)];
    public List<object> Products { get; } =
    [
        Product(Croquetas, Starters, "Croquetas", 8.5m, tags: ["Popular"], stock: 12),
        Product(Gazpacho, Starters, "Gazpacho", 5.5m),
        Product(Flan, Desserts, "Flan", 4m, available: false, stock: 0),
    ];

    /// <summary>What was sent to change something, as "PUT path" with its body.</summary>
    public List<(string Request, JsonElement Body)> Sent { get; } = [];

    /// <summary>Refuses the next changes to that path.</summary>
    public Dictionary<string, HttpResponseMessage> Refusals { get; } = [];

    public MenuHarness()
    {
        Route(CategoriesPath, () => Categories, () => StubApi.Data(Desserts));
        Route(CategoriesPath + "/order", null, NoContent);
        foreach (var id in (Guid[])[Starters, Desserts]) Route($"{CategoriesPath}/{id}", null, NoContent);

        Route(ProductsPath, () => Products, () => StubApi.Data(Created));
        foreach (var id in (Guid[])[Croquetas, Gazpacho, Flan, Created])
        {
            Route($"{ProductsPath}/{id}", () => Detail(id), NoContent);
            Route($"{ProductsPath}/{id}/options", null, NoContent);
            Route($"{ProductsPath}/{id}/duplicate", null, () => StubApi.Data(Created));
        }
        Route("api/v1/menu/images", null, () => StubApi.Data("/api/v1/media/t/photo.png"));
    }

    private static HttpResponseMessage NoContent() => new(HttpStatusCode.NoContent);

    private void Route(string path, Func<object>? read, Func<HttpResponseMessage> change) => Api.OnAsync(path, async request =>
    {
        if (request.Method == HttpMethod.Get && read is not null) return StubApi.Data(read());
        var body = request.Content is JsonContent ? await request.Content.ReadFromJsonAsync<JsonElement>() : default;
        Sent.Add(($"{request.Method} {path}", body));
        return Refusals.TryGetValue(path, out var refusal) ? refusal : change();
    });

    public static object Category(Guid id, string name, int sortOrder, bool hidden = false) => new
    {
        id, restaurantId = TestServices.RestaurantId, name, description = (string?)null, imageUrl = (string?)null, sortOrder,
        isHidden = hidden,
    };

    public static object Product(
        Guid id, Guid categoryId, string name, decimal price, bool available = true, string[]? tags = null, int? stock = null,
        string? imageUrl = null) => new
    {
        id, categoryId, name, description = "", price, currency = "EUR", imageUrl, isAvailable = available, sortOrder = 0,
        preparationMinutes = 10, allergens = Array.Empty<string>(), tags = tags ?? [], stockTracking = stock is not null,
        stockQuantity = stock,
    };

    /// <summary>Croquetas with one option group, whatever the id.</summary>
    public static object Detail(Guid id) => new
    {
        id, categoryId = Starters, restaurantId = TestServices.RestaurantId, name = "Croquetas",
        description = "De jamón", price = 8.5m, currency = "EUR", imageUrl = (string?)null,
        allergens = new[] { "leche", "Gluten", "Kiwi" }, tags = new[] { "Popular" }, isAvailable = true, stockTracking = true,
        stockQuantity = 12, sortOrder = 0, preparationMinutes = 10, createdAt = TestServices.Now, updatedAt = TestServices.Now,
        optionGroups = new[]
        {
            new
            {
                id = Guid.Parse("80000000-0000-0000-0000-000000000001"), name = "Tamaño", selection = "single", required = true,
                maxSelections = (int?)null,
                options = new[]
                {
                    new { id = Guid.Parse("81000000-0000-0000-0000-000000000001"), name = "Media", supplement = 0m, isAvailable = true },
                    new { id = Guid.Parse("81000000-0000-0000-0000-000000000002"), name = "Entera", supplement = 4.5m, isAvailable = true },
                },
            },
        },
    };

    public async Task<MenuViewModel> MenuAsync()
    {
        Services.Navigation.NavigateTo(Routes.Menu);
        var menu = Services.Menu();
        _screens.Add(menu);
        await Eventually.UntilAsync(() => menu.State != WidgetLoadState.Loading);
        return menu;
    }

    public JsonElement Body(string request) => Sent.Single(s => s.Request == request).Body;

    public void Dispose()
    {
        foreach (var screen in _screens) screen.Dispose();
    }
}
