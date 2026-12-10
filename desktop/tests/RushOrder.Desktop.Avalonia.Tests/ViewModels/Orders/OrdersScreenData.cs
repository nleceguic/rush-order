using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using RushOrder.Desktop.Avalonia.Tests.Support;
using static RushOrder.Desktop.Avalonia.Tests.Support.TestServices;

namespace RushOrder.Desktop.Avalonia.Tests.ViewModels.Orders;

/// <summary>What the API answers on the Pedidos screen, and what the screen sent it.</summary>
internal static class OrdersScreenData
{
    public static readonly Guid Mesa4 = Guid.Parse("40000000-0000-0000-0000-000000000004");

    public static object Item(Guid id, string name, int quantity = 1, decimal price = 5m, string? notes = null) => new
    {
        id, productId = Guid.NewGuid(), name, unitPrice = price, currency = "EUR", quantity, notes,
        modifiers = Array.Empty<string>(), lineTotal = price * quantity,
    };

    public static object BoardOrder(
        Guid id, string status, string source = "QR", int minutesAgo = 2, string? notes = null, bool isPaid = false) => new
    {
        id, orderNumber = "#2026-0851", tableId = Mesa4, tableName = "Mesa 4", guestCount = 2, status, source, notes,
        total = 22.5m, currency = "EUR", isPaid, isLate = false, placedAt = Now.AddMinutes(-minutesAgo),
        statusChangedAt = Now.AddMinutes(-minutesAgo),
        items = new[] { Item(Guid.NewGuid(), "Croquetas", 2) },
    };

    public static TestServices WithBoard(this TestServices services, params object[] orders)
    {
        services.Api.OnData("api/v1/orders/board", new { kitchenTargetMinutes = 15, orders });
        return services;
    }

    public static object Bill(
        decimal total = 21m, decimal paid = 0, decimal reserved = 0, string? splitMode = null, int? splitParts = null,
        int sharesTaken = 0, int rounds = 1, object[]? lines = null) => new
    {
        tableId = Mesa4, tableName = "Mesa 4", rounds, currency = "EUR", total, paid, reserved,
        remaining = total - paid - reserved, isSettled = false, splitMode, splitParts, equalSharesTaken = sharesTaken,
        lines = lines ?? [], taxAmount = 1.91m, taxRate = 0.10m,
    };

    public static object BillLine(Guid id, string name, decimal total, string state = "Unpaid") => new
    {
        orderItemId = id, orderId = Guid.NewGuid(), name, quantity = 1, modifiers = Array.Empty<string>(), lineTotal = total, state,
    };

    /// <summary>Answers the route and keeps the JSON bodies it received.</summary>
    public static List<JsonElement> Capture(this StubApi api, string path, Func<HttpResponseMessage> respond)
    {
        var bodies = new List<JsonElement>();
        api.OnAsync(path, async request =>
        {
            if (request.Content is not null) bodies.Add(await request.Content.ReadFromJsonAsync<JsonElement>());
            return respond();
        });
        return bodies;
    }

    public static HttpResponseMessage NoContent() => new(HttpStatusCode.NoContent);

    /// <summary>A refusal carrying the API's code, as the business rules answer.</summary>
    public static HttpResponseMessage Refused(string code) => new(HttpStatusCode.UnprocessableEntity)
    {
        Content = JsonContent.Create(new { status = "error", message = "Refused.", errors = new[] { code } }),
    };

    // Amounts are written with a no-break space before the euro sign.
    public static string Plain(string? text) => (text ?? "").Replace(' ', ' ').Replace(' ', ' ');
}
