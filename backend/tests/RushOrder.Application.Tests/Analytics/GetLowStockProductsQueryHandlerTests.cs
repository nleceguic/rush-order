using FluentAssertions;
using Moq;
using RushOrder.Application.Analytics.DTOs;
using RushOrder.Application.Analytics.Queries;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Tests.Common.Builders;

namespace RushOrder.Application.Tests.Analytics;

public sealed class GetLowStockProductsQueryHandlerTests
{
    [Fact]
    public async Task Handle_AsksForProductsAtOrBelowTheAlertLine_AndKeepsTheirOrder()
    {
        var soldOut = Guid.NewGuid();
        var croquetas = Guid.NewGuid();
        var analytics = new Mock<IHomeAnalyticsRepository>();
        analytics.Setup(a => a.GetLowStockAsync(TenantDefaults.RestaurantId, 5, It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                new LowStockRow { ProductId = soldOut, Name = "Tarta de queso", StockQuantity = 0, IsAvailable = false },
                new LowStockRow { ProductId = croquetas, Name = "Croquetas", StockQuantity = 4, IsAvailable = true },
            ]);

        var result = await new GetLowStockProductsQueryHandler(analytics.Object)
            .Handle(new GetLowStockProductsQuery(TenantDefaults.RestaurantId), CancellationToken.None);

        result.Should().Equal(
            new LowStockProductDto(soldOut, "Tarta de queso", 0, false),
            new LowStockProductDto(croquetas, "Croquetas", 4, true));
    }
}
