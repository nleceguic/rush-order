using System.Net;
using System.Text.Json;
using Avalonia.Headless.XUnit;
using Microsoft.Extensions.Logging.Abstractions;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Avalonia.ViewModels;
using RushOrder.Desktop.Avalonia.ViewModels.Orders;
using RushOrder.Desktop.Core.Menu;
using RushOrder.Desktop.Core.Orders;
using RushOrder.Desktop.Core.Tables;
using Xunit;
using static RushOrder.Desktop.Avalonia.Tests.Support.TestServices;
using static RushOrder.Desktop.Avalonia.Tests.ViewModels.Orders.OrdersScreenData;

namespace RushOrder.Desktop.Avalonia.Tests.ViewModels.Orders;

public class NewOrderDialogViewModelTests
{
    private static readonly Guid Free = Guid.NewGuid();
    private static readonly Guid Busy = Guid.NewGuid();
    private static readonly Guid Dirty = Guid.NewGuid();
    private static readonly Guid Starters = Guid.NewGuid();
    private static readonly Guid Drinks = Guid.NewGuid();
    private static readonly Guid Gazpacho = Guid.NewGuid();
    private static readonly Guid Pulpo = Guid.NewGuid();
    private static readonly Guid Cana = Guid.NewGuid();

    private static object Product(Guid id, Guid category, string name, decimal price, bool available = true) => new
    {
        id, categoryId = category, name, description = (string?)null, price, currency = "EUR", imageUrl = (string?)null,
        isAvailable = available, sortOrder = 0, preparationMinutes = 5,
    };

    private static TestServices Restaurant()
    {
        var services = new TestServices().SignedInAs("Waiter").WithFloorPlan(
            FloorTable(Free, "Mesa 1", capacity: 4), FloorTable(Busy, "Mesa 2", "Occupied"), FloorTable(Dirty, "Mesa 3", "Cleaning"));
        services.Api.OnData("api/v1/menu/categories", new[]
        {
            new { id = Drinks, restaurantId = RestaurantId, name = "Bebidas", sortOrder = 2 },
            new { id = Starters, restaurantId = RestaurantId, name = "Entrantes", sortOrder = 1 },
        });
        services.Api.OnData("api/v1/menu/products", new[]
        {
            Product(Cana, Drinks, "Caña", 2.5m), Product(Gazpacho, Starters, "Gazpacho", 5.5m),
            Product(Pulpo, Starters, "Pulpo", 12m, available: false),
        });
        services.Api.OnData($"api/v1/menu/products/{Cana}",
            new { id = Cana, name = "Caña", price = 2.5m, isAvailable = true, optionGroups = Array.Empty<object>() });
        services.Api.OnData($"api/v1/menu/products/{Gazpacho}", new
        {
            id = Gazpacho, name = "Gazpacho", price = 5.5m, isAvailable = true,
            optionGroups = new[]
            {
                new
                {
                    id = Guid.NewGuid(), name = "Ración", selection = "single", required = true, maxSelections = (int?)null,
                    options = new[]
                    {
                        new { id = Guid.NewGuid(), name = "Media", supplement = 0m, isAvailable = true },
                        new { id = Guid.NewGuid(), name = "Entera", supplement = 3m, isAvailable = true },
                    },
                },
            },
        });
        return services;
    }

    private static NewOrderDialogViewModel Dialog(TestServices s) => new(
        new OrdersApiClient(s.Api.CreateClient(), NullLogger<OrdersApiClient>.Instance),
        new TablesApiClient(s.Api.CreateClient(), NullLogger<TablesApiClient>.Instance),
        new MenuApiClient(s.Api.CreateClient(), NullLogger<MenuApiClient>.Instance),
        s.Session);

    private static async Task<NewOrderDialogViewModel> OpenAsync(TestServices s, Guid? table = null)
    {
        var dialog = Dialog(s);
        dialog.ShowNew(table);
        await Eventually.UntilAsync(() => dialog.State != WidgetLoadState.Loading);
        return dialog;
    }

    private static Task Add(NewOrderDialogViewModel dialog, string name) =>
        dialog.AddProductCommand.ExecuteAsync(dialog.Products.Single(p => p.Name == name));

    private static List<JsonElement> CaptureCreate(TestServices s) => s.Api.Capture("api/v1/orders",
        () => StubApi.Data(new { orderId = Guid.NewGuid(), orderNumber = "#2026-0001" }, HttpStatusCode.Created));

    [AvaloniaFact]
    public async Task The_menu_is_browsed_by_category_and_searched_whole()
    {
        var dialog = await OpenAsync(Restaurant());

        Assert.Equal(["Mesa 1", "Mesa 2"], dialog.Tables.Select(t => t.Name));
        Assert.Equal(["Toda la carta", "Entrantes", "Bebidas"], dialog.Categories.Select(c => c.Name));
        dialog.SelectedCategory = dialog.Categories[2];
        Assert.Equal(["Caña"], dialog.Products.Select(p => p.Name));
        dialog.Query = "pul";
        Assert.Equal("Agotado", Assert.Single(dialog.Products).Detail);
        dialog.Query = "cana";
        Assert.Equal(["Caña"], dialog.Products.Select(p => p.Name));
    }

    [AvaloniaFact]
    public async Task A_dish_with_options_asks_for_them_and_adds_the_supplement()
    {
        var dialog = await OpenAsync(Restaurant(), Busy);

        await Add(dialog, "Gazpacho");
        var picker = dialog.Picker!;
        Assert.False(picker.ConfirmCommand.CanExecute(null));
        picker.Groups[0].Options[0].IsChosen = true;
        picker.Groups[0].Options[1].IsChosen = true;
        Assert.False(picker.Groups[0].Options[0].IsChosen);
        Assert.Equal("Añadir · 8,50 €", Plain(picker.ConfirmLabel));
        picker.ConfirmCommand.Execute(null);

        Assert.Null(dialog.Picker);
        Assert.Equal(("Entera", 8.5m), (dialog.Lines[0].Options, dialog.Lines[0].UnitPrice));
        Assert.Equal("8,50 €", Plain(dialog.TotalText));
    }

    [AvaloniaFact]
    public async Task An_order_at_a_free_table_seats_the_guests_first()
    {
        var services = Restaurant();
        var opened = services.Api.Capture($"api/v1/tables/{Free}/open", NoContent);
        var created = CaptureCreate(services);
        var dialog = await OpenAsync(services, Free);
        Assert.True(dialog.AsksForGuests);
        dialog.LessGuestsCommand.Execute(null);
        await Add(dialog, "Caña");
        await Add(dialog, "Caña");
        dialog.Lines[0].Note = "Sin espuma";
        dialog.Notes = "Cumpleaños";

        await dialog.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal(3, Assert.Single(opened).GetProperty("guestCount").GetInt32());
        var order = Assert.Single(created);
        var item = Assert.Single(order.GetProperty("items").EnumerateArray());
        Assert.Equal(Free, order.GetProperty("tableId").GetGuid());
        Assert.Equal("Manual", order.GetProperty("source").GetString());
        Assert.Equal("Cumpleaños", order.GetProperty("notes").GetString());
        Assert.Equal((2, "Sin espuma"), (item.GetProperty("quantity").GetInt32(), item.GetProperty("notes").GetString()));
        Assert.False(dialog.IsOpen);
    }

    [AvaloniaFact]
    public async Task A_retry_does_not_open_the_table_twice()
    {
        var services = Restaurant();
        var opened = services.Api.Capture($"api/v1/tables/{Free}/open", NoContent);
        services.Api.On("api/v1/orders", _ => StubApi.Status(HttpStatusCode.UnprocessableEntity, "Product is not available."));
        var dialog = await OpenAsync(services, Free);
        await Add(dialog, "Caña");

        await dialog.ConfirmCommand.ExecuteAsync(null);
        Assert.Equal("Algún plato o la mesa ya no están disponibles. Revisa el pedido.", dialog.Error);
        CaptureCreate(services);
        await dialog.ConfirmCommand.ExecuteAsync(null);

        Assert.Single(opened);
        Assert.False(dialog.IsOpen);
    }

    [AvaloniaFact]
    public async Task Nothing_is_sent_without_a_table_and_a_dish()
    {
        var dialog = await OpenAsync(Restaurant(), Dirty);

        Assert.Equal("Esa mesa está por limpiar. Elige otra o márcala limpia en Mesas.", dialog.Error);
        await Add(dialog, "Caña");
        Assert.False(dialog.ConfirmCommand.CanExecute(null));
        dialog.SelectedTable = dialog.Tables.Single(t => t.Id == Busy);
        Assert.True(dialog.ConfirmCommand.CanExecute(null));
        Assert.False(dialog.AsksForGuests);
    }

    [AvaloniaFact]
    public async Task Adding_to_an_order_keeps_only_the_dishes_that_failed()
    {
        var services = Restaurant();
        var order = Guid.NewGuid();
        var calls = 0;
        services.Api.On($"api/v1/orders/{order}/items", _ => ++calls == 1 ? NoContent() : Refused("order.not_editable"));
        var dialog = Dialog(services);
        dialog.ShowAdd(order, "#2026-0851", "Mesa 2");
        await Eventually.UntilAsync(() => dialog.State == WidgetLoadState.Ready);
        await Add(dialog, "Caña");
        await Add(dialog, "Gazpacho");
        dialog.Picker!.Groups[0].Options[0].IsChosen = true;
        dialog.Picker.ConfirmCommand.Execute(null);

        await dialog.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal("Gazpacho", Assert.Single(dialog.Lines).Name);
        Assert.Equal("El pedido ya está en cocina o cerrado y no se puede cambiar.", dialog.Error);
        Assert.True(dialog.IsOpen);
    }
}
