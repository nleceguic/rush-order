using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RushOrder.API.IntegrationTests.Infrastructure;
using RushOrder.Infrastructure.Persistence;

namespace RushOrder.API.IntegrationTests.FlowTests;

/// <summary>Clients book and list in their own time zone: the day asked for is their calendar
/// day, not the UTC one.</summary>
public sealed class ReservationDayTests : IntegrationTestBase
{
    private static readonly TimeZoneInfo Madrid = TimeZoneInfo.FindSystemTimeZoneById("Europe/Madrid");

    public ReservationDayTests(ApiFactory factory) : base(factory) { }

    [Fact]
    public async Task ADayInMadrid_ListsItsLateBookings_AndLeavesTheNextDaysToIt()
    {
        var owner = await Auth.GetOwnerClientAsync();
        Guid restaurantId;
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            restaurantId = (await db.Restaurants.IgnoreQueryFilters().FirstAsync()).Id;
        }

        var day = DateTime.SpecifyKind(DateTime.UtcNow.Date.AddDays(5), DateTimeKind.Unspecified);
        var offset = Madrid.GetUtcOffset(day.AddHours(12));
        DateTimeOffset Local(DateTime date, int hour, int minute) => new(date.AddHours(hour).AddMinutes(minute), offset);

        // 21:45 on the day, and 00:30 the day after: in UTC both fall on the same calendar day.
        var dinner = await BookAsync(owner, restaurantId, "Cena tardía", Local(day, 21, 45));
        var afterMidnight = await BookAsync(owner, restaurantId, "Pasada la medianoche", Local(day.AddDays(1), 0, 30));

        var listed = await ListAsync(owner, restaurantId, Local(day, 0, 0));
        var nextDay = await ListAsync(owner, restaurantId, Local(day.AddDays(1), 0, 0));

        listed.Should().Contain(dinner).And.NotContain(afterMidnight);
        nextDay.Should().Contain(afterMidnight).And.NotContain(dinner);
    }

    private static async Task<Guid> BookAsync(HttpClient client, Guid restaurantId, string guest, DateTimeOffset at)
    {
        // Sent with the client's own offset, as the apps do.
        var response = await client.PostAsJsonAsync("/api/v1/reservations", new
        {
            restaurantId, guestName = guest, guestPhone = "+34 600 000 000", partySize = 2,
            reservedAt = at.ToString("o"),
        });
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("data").GetProperty("reservationId").GetGuid();
    }

    private static async Task<List<Guid>> ListAsync(HttpClient client, Guid restaurantId, DateTimeOffset day)
    {
        var body = await client.GetFromJsonAsync<JsonElement>(
            $"/api/v1/reservations?restaurantId={restaurantId}&date={Uri.EscapeDataString(day.ToString("o"))}");
        return body.GetProperty("data").EnumerateArray().Select(r => r.GetProperty("id").GetGuid()).ToList();
    }
}
