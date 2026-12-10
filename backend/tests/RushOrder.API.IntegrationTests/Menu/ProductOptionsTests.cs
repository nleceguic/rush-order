using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RushOrder.API.IntegrationTests.Infrastructure;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;
using RushOrder.Infrastructure.Persistence;
using RushOrder.Infrastructure.Persistence.Migrations;

namespace RushOrder.API.IntegrationTests.Menu;

public sealed class ProductOptionsTests : IntegrationTestBase
{
    private const string Croquetas = "Croquetas de jamón ibérico";

    public ProductOptionsTests(ApiFactory factory) : base(factory) { }

    [Fact]
    public async Task PublicMenu_ListsEachDishOptionGroups()
    {
        var (table, _) = await GetSeededAsync();
        var client = Factory.CreateClient();

        var body = await client.GetFromJsonAsync<JsonElement>($"/api/v1/menu/public/{table.QrCode}");

        var products = body.GetProperty("data").GetProperty("categories").EnumerateArray()
            .SelectMany(c => c.GetProperty("products").EnumerateArray())
            .ToList();
        var croquetas = products.Single(p => p.GetProperty("name").GetString() == Croquetas);
        var group = croquetas.GetProperty("optionGroups").EnumerateArray().Should().ContainSingle().Subject;
        group.GetProperty("name").GetString().Should().Be("Ración");
        group.GetProperty("selection").GetString().Should().Be("single");
        group.GetProperty("required").GetBoolean().Should().BeTrue();
        group.GetProperty("options").EnumerateArray()
            .Select(o => (o.GetProperty("name").GetString(), o.GetProperty("supplement").GetDecimal()))
            .Should().Equal(("Media ración · 6 uds", 0m), ("Ración · 12 uds", 7.00m));

        products.Where(p => p.GetProperty("name").GetString() == "Pan con tomate")
            .Should().ContainSingle()
            .Which.GetProperty("optionGroups").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task GuestOrder_WithOptions_IsPricedAndLabelledByTheServer()
    {
        var (table, croquetas) = await GetSeededAsync();
        var fullPortion = croquetas.OptionGroups[0].Options[1].Id;
        var guest = await Auth.GetTableSessionClientAsync(table.QrCode);

        var response = await guest.PostAsJsonAsync("/api/v1/orders", new
        {
            tableId = table.Id,
            items = new[] { new { productId = croquetas.Id, quantity = 2, notes = "Bien doradas", optionIds = new[] { fullPortion } } },
            source = "QR"
        });

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var orderId = (await response.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("data").GetProperty("orderId").GetGuid();

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var order = await db.Orders.IgnoreQueryFilters().Include(o => o.Items).SingleAsync(o => o.Id == orderId);
        var item = order.Items.Should().ContainSingle().Subject;
        item.UnitPrice.Amount.Should().Be(15.50m);
        item.Modifiers.Should().Equal("Ración: Ración · 12 uds");
        item.OptionIds.Should().Equal(fullPortion);
        item.Notes.Should().Be("Bien doradas");
        order.Total.Amount.Should().Be(31.00m);
    }

    [Fact]
    public async Task SecondRound_WithOptions_IsPricedByTheServer()
    {
        var (table, croquetas) = await GetSeededAsync();
        var halfPortion = croquetas.OptionGroups[0].Options[0].Id;
        var fullPortion = croquetas.OptionGroups[0].Options[1].Id;
        var guest = await Auth.GetTableSessionClientAsync(table.QrCode);

        var created = await guest.PostAsJsonAsync("/api/v1/orders", new
        {
            tableId = table.Id,
            items = new[] { new { productId = croquetas.Id, quantity = 1, optionIds = new[] { halfPortion } } },
            source = "QR"
        });
        var orderId = (await created.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("data").GetProperty("orderId").GetGuid();

        var round = await guest.PostAsJsonAsync($"/api/v1/orders/{orderId}/items", new
        {
            productId = croquetas.Id,
            quantity = 1,
            optionIds = new[] { fullPortion }
        });
        var refused = await guest.PostAsJsonAsync($"/api/v1/orders/{orderId}/items", new
        {
            productId = croquetas.Id,
            quantity = 1
        });

        round.StatusCode.Should().Be(HttpStatusCode.NoContent);
        refused.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        var order = await guest.GetFromJsonAsync<JsonElement>($"/api/v1/orders/{orderId}");
        var items = order.GetProperty("data").GetProperty("items").EnumerateArray().ToList();
        items.Should().HaveCount(2, "a half portion and a full one are separate lines");
        order.GetProperty("data").GetProperty("total").GetDecimal().Should().Be(24.00m);
    }

    [Fact]
    public async Task GuestOrder_WithoutARequiredOption_Returns422()
    {
        var (table, croquetas) = await GetSeededAsync();
        var guest = await Auth.GetTableSessionClientAsync(table.QrCode);

        var response = await guest.PostAsJsonAsync("/api/v1/orders", new
        {
            tableId = table.Id,
            items = new[] { new { productId = croquetas.Id, quantity = 1 } },
            source = "QR"
        });

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task SetOptions_AsOwner_ReplacesTheGroupsAndKeepsGivenIds()
    {
        var (_, croquetas) = await GetSeededAsync();
        var halfPortion = croquetas.OptionGroups[0].Options[0];
        var owner = await Auth.GetOwnerClientAsync();

        var response = await owner.PutAsJsonAsync($"/api/v1/menu/products/{croquetas.Id}/options", new object[]
        {
            new
            {
                id = croquetas.OptionGroups[0].Id, name = "Ración", selection = "single", required = true,
                options = new object[]
                {
                    new { id = halfPortion.Id, name = halfPortion.Name, supplement = 0m },
                    new { name = "Ración · 12 uds", supplement = 7.50m },
                },
            },
            new
            {
                name = "Salsas", selection = "multiple", required = false, maxSelections = 1,
                options = new object[] { new { name = "Alioli", supplement = 0.80m, isAvailable = false } },
            },
        });

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var saved = await LoadAsync(croquetas.Id);
        saved.OptionGroups.Select(g => g.Name).Should().Equal("Ración", "Salsas");
        saved.OptionGroups[0].Options[0].Id.Should().Be(halfPortion.Id);
        saved.OptionGroups[0].Options[1].Supplement.Should().Be(7.50m);
        saved.OptionGroups[1].Selection.Should().Be(OptionSelection.Multiple);
        saved.OptionGroups[1].MaxSelections.Should().Be(1);
        saved.OptionGroups[1].Options[0].IsAvailable.Should().BeFalse();
    }

    [Fact]
    public async Task SetOptions_LimitAboveTheNumberOfOptions_Returns422AndKeepsTheGroups()
    {
        var (_, croquetas) = await GetSeededAsync();
        var owner = await Auth.GetOwnerClientAsync();

        var response = await owner.PutAsJsonAsync($"/api/v1/menu/products/{croquetas.Id}/options", new object[]
        {
            new
            {
                name = "Extras", selection = "multiple", required = false, maxSelections = 3,
                options = new object[] { new { name = "Huevo", supplement = 1m } },
            },
        });

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await LoadAsync(croquetas.Id)).OptionGroups.Should().ContainSingle(g => g.Name == "Ración");
    }

    [Fact]
    public async Task SetOptions_AsWaiter_Returns403()
    {
        var (_, croquetas) = await GetSeededAsync();
        var waiter = await Auth.GetWaiterClientAsync();

        var response = await waiter.PutAsJsonAsync($"/api/v1/menu/products/{croquetas.Id}/options", Array.Empty<object>());

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ProductsWithoutOptions_StoreAnEmptyListAndCanBeFilteredOn()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var withoutOptions = await db.Products.IgnoreQueryFilters()
            .Where(p => p.OptionGroups.Count == 0)
            .Select(p => p.Name)
            .ToListAsync();
        var nulls = await db.Database
            .SqlQueryRaw<int>("SELECT count(*)::int AS \"Value\" FROM products WHERE option_groups IS NULL")
            .SingleAsync();

        withoutOptions.Should().Contain("Pan con tomate").And.NotContain(Croquetas);
        nulls.Should().Be(0);
    }

    [Fact]
    public async Task OrdersSavedBeforeModifiersWereStored_LoadAfterTheBackfill()
    {
        using (var scope = Factory.Services.CreateScope())
        {
            await using var owner = Factory.CreateOwnerDbContext(scope);
            await owner.Database.ExecuteSqlRawAsync("""
                UPDATE orders
                SET items = (SELECT jsonb_agg(i - 'Modifiers' - 'OptionIds') FROM jsonb_array_elements(items) i)
                """);
            await owner.Database.ExecuteSqlRawAsync(AddProductOptionGroups.BackfillOrderItemModifiersSql);
        }

        using var readScope = Factory.Services.CreateScope();
        var db = readScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var orders = await db.Orders.IgnoreQueryFilters().ToListAsync();

        orders.Should().NotBeEmpty();
        orders.SelectMany(o => o.Items).Should().OnlyContain(i => i.Modifiers.Count == 0 && i.OptionIds.Count == 0);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────────

    private async Task<(Table Table, Product Croquetas)> GetSeededAsync()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var croquetas = await db.Products.IgnoreQueryFilters().SingleAsync(p => p.Name == Croquetas);
        var table = await db.Tables.IgnoreQueryFilters()
            .FirstAsync(t => t.RestaurantId == croquetas.RestaurantId && t.Status == TableStatus.Free);
        return (table, croquetas);
    }

    private async Task<Product> LoadAsync(Guid productId)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Products.IgnoreQueryFilters().AsNoTracking().SingleAsync(p => p.Id == productId);
    }
}
