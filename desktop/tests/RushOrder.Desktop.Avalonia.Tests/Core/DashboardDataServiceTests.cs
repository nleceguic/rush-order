using System.Net;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Core.Results;
using RushOrder.Desktop.Core.Session;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.Core;

public class DashboardDataServiceTests
{
    [Fact]
    public async Task GetKpiAsync_reports_Offline_when_the_API_is_unreachable()
    {
        var services = TestServices.Offline();

        var result = await services.Dashboard().GetKpiAsync(TestContext.Current.CancellationToken);

        Assert.False(result.IsSuccess);
        Assert.Equal(ApiErrorKind.Offline, result.Error!.Kind);
    }

    [Fact]
    public async Task GetKpiAsync_fails_when_the_tables_call_fails_instead_of_counting_zero_tables()
    {
        var services = new TestServices().WithDashboard();
        services.Api.On("api/v1/tables", _ => StubApi.Status(HttpStatusCode.InternalServerError));

        var result = await services.Dashboard().GetKpiAsync(TestContext.Current.CancellationToken);

        Assert.False(result.IsSuccess);
        Assert.Equal(ApiErrorKind.Server, result.Error!.Kind);
    }

    [Fact]
    public async Task GetKpiAsync_maps_the_API_figures()
    {
        var services = new TestServices().WithDashboard(revenueToday: 1250m, pending: 3, inProgress: 2, completed: 1, tables: 10);

        var kpi = (await services.Dashboard().GetKpiAsync(TestContext.Current.CancellationToken)).Value!;

        Assert.Equal(1250m, kpi.RevenueToday);
        Assert.Equal(3, kpi.OrdersPending);
        Assert.Equal(2, kpi.OrdersInProgress);
        Assert.Equal(10, kpi.TablesTotal);
        Assert.Equal(5, kpi.TablesOccupied); // 50 % of 10
        Assert.Equal(25m, kpi.AvgTicketChangePercent);
    }

    [Fact]
    public async Task With_no_sales_yesterday_the_ticket_has_no_comparison()
    {
        var services = new TestServices().WithDashboard(revenueYesterday: 0m);

        var kpi = (await services.Dashboard().GetKpiAsync(TestContext.Current.CancellationToken)).Value!;

        Assert.Null(kpi.AvgTicketChangePercent);
    }

    [Fact]
    public async Task Requests_carry_the_current_restaurant()
    {
        var services = new TestServices().WithDashboard();
        var restaurantId = Guid.NewGuid();
        services.Session.SetRestaurant(new RestaurantInfo(restaurantId, "El Rincón del Chef", null));

        await services.Dashboard().GetKpiAsync(TestContext.Current.CancellationToken);

        Assert.All(services.Api.Requests, r => Assert.Contains($"restaurantId={restaurantId}", r.Query));
    }

    [Fact]
    public async Task GetUpcomingReservationsAsync_keeps_the_next_three_that_are_not_cancelled()
    {
        var services = new TestServices();
        var now = TestServices.Now;
        services.Api.OnData("api/v1/reservations", new object[]
        {
            Reservation("Pasada", now.AddHours(-1), "Confirmed"),
            Reservation("Cancelada", now.AddMinutes(10), "Cancelled"),
            Reservation("Cuarta", now.AddHours(4), "Confirmed"),
            Reservation("Primera", now.AddMinutes(30), "Confirmed"),
            Reservation("Segunda", now.AddHours(1), "Pending"),
            Reservation("Tercera", now.AddHours(2), "Confirmed"),
        });

        var result = await services.Dashboard().GetUpcomingReservationsAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["Primera", "Segunda", "Tercera"], result.Value!.Select(r => r.CustomerName));
    }

    private static object Reservation(string guest, DateTimeOffset at, string status) => new
    {
        id = Guid.NewGuid(), tableId = (Guid?)null, guestName = guest, partySize = 2, reservedAt = at, status,
        notes = (string?)null,
    };
}
