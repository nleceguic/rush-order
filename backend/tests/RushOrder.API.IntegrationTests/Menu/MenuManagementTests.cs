using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RushOrder.API.IntegrationTests.Infrastructure;
using RushOrder.Domain.Entities;
using RushOrder.Infrastructure.Persistence;

namespace RushOrder.API.IntegrationTests.Menu;

public sealed class MenuManagementTests : IntegrationTestBase
{
    private const string Pulpo = "Pulpo a la gallega";

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];

    public MenuManagementTests(ApiFactory factory) : base(factory) { }

    // ── Categories ───────────────────────────────────────────────────────────

    [Fact]
    public async Task HidingACategory_TakesItOffTheGuestsMenu_ButNotOffTheStaffs()
    {
        var (table, dish) = await SeededAsync();
        var owner = await Auth.GetOwnerClientAsync();
        (await MenuAsync(table)).Select(c => c.Id()).Should().Contain(dish.CategoryId);

        var hide = await owner.PutAsJsonAsync($"/api/v1/menu/categories/{dish.CategoryId}", new { isHidden = true });

        hide.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await MenuAsync(table)).Select(c => c.Id()).Should().NotContain(dish.CategoryId);
        var staff = await DataAsync(owner, $"/api/v1/menu/categories?restaurantId={table.RestaurantId}");
        staff.EnumerateArray().Single(c => c.Id() == dish.CategoryId).GetProperty("isHidden").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task ADishOfAHiddenCategory_IsRefusedToGuests_AndServedToStaff()
    {
        var (table, dish) = await SeededAsync();
        var owner = await Auth.GetOwnerClientAsync();
        await owner.PutAsJsonAsync($"/api/v1/menu/categories/{dish.CategoryId}", new { isHidden = true });
        var order = new { tableId = table.Id, items = new[] { new { productId = dish.Id, quantity = 1 } }, source = "QR" };

        var guest = await (await Auth.GetTableSessionClientAsync(table.QrCode)).PostAsJsonAsync("/api/v1/orders", order);
        var waiter = await (await Auth.GetWaiterClientAsync()).PostAsJsonAsync("/api/v1/orders", order);

        guest.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        waiter.StatusCode.Should().Be(HttpStatusCode.Created, await waiter.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task DeletingACategoryWithDishes_TakesItOffTheGuestsMenu()
    {
        var (table, dish) = await SeededAsync();
        var owner = await Auth.GetOwnerClientAsync();

        await owner.DeleteAsync($"/api/v1/menu/categories/{dish.CategoryId}");

        (await MenuAsync(table)).Select(c => c.Id()).Should().NotContain(dish.CategoryId);
    }

    [Fact]
    public async Task ReorderingCategories_ChangesTheOrderGuestsSee()
    {
        var (table, _) = await SeededAsync();
        var owner = await Auth.GetOwnerClientAsync();
        var reversed = (await MenuAsync(table)).Select(c => c.Id()).Reverse().ToList();

        var response = await owner.PutAsJsonAsync("/api/v1/menu/categories/order",
            reversed.Select((id, i) => new { categoryId = id, sortOrder = i }));

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await MenuAsync(table)).Select(c => c.Id()).Should().Equal(reversed);
    }

    // ── Products ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task EditingADish_MovesItAndClearsWhatIsEmptied_AndGuestsSeeItAtOnce()
    {
        var (table, dish) = await SeededAsync();
        var owner = await Auth.GetOwnerClientAsync();
        var target = (await MenuAsync(table)).Select(c => c.Id()).First(id => id != dish.CategoryId);

        var response = await owner.PutAsJsonAsync($"/api/v1/menu/products/{dish.Id}", new
        {
            name = "Pulpo a feira", description = "", price = 19.5m, imageUrl = "",
            categoryId = target, allergens = new[] { "Moluscos" }, tags = new[] { "New" },
        });

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var category = (await MenuAsync(table)).Single(c => c.Id() == target);
        var shown = category.GetProperty("products").EnumerateArray().Single(p => p.Id() == dish.Id);
        shown.GetProperty("name").GetString().Should().Be("Pulpo a feira");
        shown.GetProperty("price").GetDecimal().Should().Be(19.5m);
        shown.GetProperty("description").ValueKind.Should().Be(JsonValueKind.Null);
        shown.GetProperty("imageUrl").ValueKind.Should().Be(JsonValueKind.Null);
        shown.GetProperty("tags").EnumerateArray().Select(t => t.GetString()).Should().Equal("new");
    }

    [Fact]
    public async Task ProductList_CarriesWhatTheMenuScreenShows()
    {
        var (table, dish) = await SeededAsync();
        var owner = await Auth.GetOwnerClientAsync();

        var list = await DataAsync(owner, $"/api/v1/menu/products?restaurantId={table.RestaurantId}&pageSize=100");

        var row = list.EnumerateArray().Single(p => p.Id() == dish.Id);
        row.GetProperty("stockTracking").GetBoolean().Should().BeTrue();
        row.GetProperty("stockQuantity").GetInt32().Should().Be(dish.StockQuantity);
        row.GetProperty("allergens").GetArrayLength().Should().Be(dish.Allergens.Count);
        row.GetProperty("tags").GetArrayLength().Should().Be(dish.Tags.Count);
    }

    [Fact]
    public async Task DuplicatingADish_CopiesItsOptionsUnderNewIds_AndKeepsItOffSale()
    {
        var owner = await Auth.GetOwnerClientAsync();
        var source = await FindAsync("Croquetas de jamón ibérico");

        var response = await owner.PostAsJsonAsync($"/api/v1/menu/products/{source.Id}/duplicate", new { name = "Croquetas (copia)" });

        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var copy = await FindAsync("Croquetas (copia)");
        copy.IsAvailable.Should().BeFalse();
        copy.OptionGroups.Should().ContainSingle().Which.Name.Should().Be("Ración");
        copy.OptionGroups[0].Id.Should().NotBe(source.OptionGroups[0].Id);
        copy.OptionGroups[0].Options.Select(o => o.Supplement).Should().Equal(source.OptionGroups[0].Options.Select(o => o.Supplement));
        (await FindAsync(source.Name)).OptionGroups.Should().ContainSingle("the original keeps its own");
    }

    [Fact]
    public async Task AManagerCanDeleteADish_AndAWaiterCannot()
    {
        var (_, dish) = await SeededAsync();
        var (manager, _, _) = await Auth.LoginAsync(TestConstants.ManagerEmail, TestConstants.DemoPassword);
        var waiter = await Auth.GetWaiterClientAsync();

        (await waiter.DeleteAsync($"/api/v1/menu/products/{dish.Id}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await manager.DeleteAsync($"/api/v1/menu/products/{dish.Id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task SettingAvailability_ToTheValueItHas_LeavesItAlone()
    {
        var (_, dish) = await SeededAsync();
        var owner = await Auth.GetOwnerClientAsync();

        for (var i = 0; i < 2; i++)
            (await owner.PatchAsync($"/api/v1/menu/products/{dish.Id}/availability?isAvailable=false", null)).EnsureSuccessStatusCode();

        (await FindAsync(Pulpo)).IsAvailable.Should().BeFalse();
    }

    [Fact]
    public async Task Stock_CanBeStartedRunOutRefilledAndStopped()
    {
        var owner = await Auth.GetOwnerClientAsync();
        var dish = await FindAsync("Pan con tomate");

        async Task<Product> SetAsync(int? quantity)
        {
            var response = await owner.PutAsJsonAsync($"/api/v1/menu/products/{dish.Id}/stock", new { quantity });
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            return await FindAsync(dish.Name);
        }

        (await SetAsync(0)).IsAvailable.Should().BeFalse();
        (await SetAsync(7)).Should().BeEquivalentTo(new { IsAvailable = true, StockTracking = true, StockQuantity = (int?)7 });
        (await SetAsync(null)).Should().BeEquivalentTo(new { IsAvailable = true, StockTracking = false, StockQuantity = (int?)null });
    }

    // ── Live updates ─────────────────────────────────────────────────────────

    [Fact]
    public async Task EditingTheMenu_IsHeardByGuests_OnceItCanBeRead()
    {
        var (table, dish) = await SeededAsync();
        var owner = await Auth.GetOwnerClientAsync();
        await MenuAsync(table); // cached with the old price
        var qr = await DataAsync(Factory.CreateClient(), $"/api/v1/qr/{table.QrCode}");
        var handler = Factory.Server.CreateHandler();
        await using var hub = new HubConnectionBuilder()
            .WithUrl("http://localhost/ws/order-tracking", options =>
            {
                options.HttpMessageHandlerFactory = _ => handler;
                options.AccessTokenProvider = () => Task.FromResult(qr.GetProperty("sessionToken").GetString());
            })
            .Build();
        var heard = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        hub.On<string>("MenuChanged", _ => heard.TrySetResult());
        await hub.StartAsync();
        await hub.InvokeAsync("JoinMenuAsync");

        await owner.PutAsJsonAsync($"/api/v1/menu/products/{dish.Id}", new { price = 33m });

        await heard.Task.WaitAsync(TimeSpan.FromSeconds(10));
        (await MenuAsync(table)).SelectMany(c => c.GetProperty("products").EnumerateArray())
            .Single(p => p.Id() == dish.Id).GetProperty("price").GetDecimal().Should().Be(33m);
    }

    // ── Photos ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task AnUploadedPhoto_CanBeReadByAnyone()
    {
        var owner = await Auth.GetOwnerClientAsync();

        // The declared name and type are wrong on purpose: the content decides.
        var upload = await owner.PostAsync("/api/v1/menu/images", Form(Png, "foto.html", "text/html"));

        upload.StatusCode.Should().Be(HttpStatusCode.Created, await upload.Content.ReadAsStringAsync());
        var path = (await upload.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetString()!;
        path.Should().StartWith("/api/v1/media/").And.EndWith(".png");
        var photo = await Factory.CreateClient().GetAsync(path);
        photo.StatusCode.Should().Be(HttpStatusCode.OK);
        photo.Content.Headers.ContentType!.MediaType.Should().Be("image/png");
        photo.Headers.GetValues("X-Content-Type-Options").Should().Equal("nosniff");
        (await photo.Content.ReadAsByteArrayAsync()).Should().Equal(Png);
    }

    [Fact]
    public async Task AFileThatIsNotAPhoto_IsRefused()
    {
        var owner = await Auth.GetOwnerClientAsync();

        var upload = await owner.PostAsync("/api/v1/menu/images", Form("<script>"u8.ToArray(), "foto.png", "image/png"));

        upload.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task AWaiterCannotUploadPhotos()
    {
        var waiter = await Auth.GetWaiterClientAsync();

        var upload = await waiter.PostAsync("/api/v1/menu/images", Form(Png, "foto.png", "image/png"));

        upload.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static MultipartFormDataContent Form(byte[] content, string name, string type)
    {
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue(type);
        return new MultipartFormDataContent { { file, "file", name } };
    }

    private async Task<(Table Table, Product Dish)> SeededAsync()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var dish = await FindAsync(Pulpo);
        var table = await db.Tables.IgnoreQueryFilters().FirstAsync(t => t.QrCode == "DEMOTABLE001");
        return (table, dish);
    }

    private async Task<Product> FindAsync(string name)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Products.IgnoreQueryFilters().AsNoTracking().SingleAsync(p => p.Name == name);
    }

    private async Task<List<JsonElement>> MenuAsync(Table table) =>
        [.. (await DataAsync(Factory.CreateClient(), $"/api/v1/menu/public/{table.QrCode}"))
            .GetProperty("categories").EnumerateArray()];

    private static async Task<JsonElement> DataAsync(HttpClient client, string url) =>
        (await client.GetFromJsonAsync<JsonElement>(url)).GetProperty("data");
}

file static class JsonExtensions
{
    public static Guid Id(this JsonElement element) => element.GetProperty("id").GetGuid();
}
