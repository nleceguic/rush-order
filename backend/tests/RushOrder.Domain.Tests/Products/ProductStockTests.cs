using FluentAssertions;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Events;
using RushOrder.Tests.Common.Builders;

namespace RushOrder.Domain.Tests.Products;

public sealed class ProductStockTests
{
    [Theory]
    [InlineData(6, false)]
    [InlineData(5, true)]
    [InlineData(1, true)]
    public void SettingStockAtOrBelowTheThreshold_ReportsItAsLow(int quantity, bool reported)
    {
        var product = new ProductBuilder().WithName("Croquetas").Build();
        product.EnableStockTracking(20);
        product.ClearDomainEvents();

        product.AdjustStock(quantity - 20);

        var low = product.DomainEvents.OfType<ProductStockLowEvent>().ToList();
        if (reported)
            low.Should().ContainSingle().Which.Should().BeEquivalentTo(new
            {
                ProductId = product.Id, product.RestaurantId, Name = "Croquetas", Remaining = quantity,
            });
        else
            low.Should().BeEmpty();
        Product.LowStockThreshold.Should().Be(5);
    }

    [Fact]
    public void RunningOut_ReportsItAsLow_AndHidesTheProduct()
    {
        var product = new ProductBuilder().Build();
        product.EnableStockTracking(3);

        product.AdjustStock(-3);

        product.IsAvailable.Should().BeFalse();
        product.DomainEvents.OfType<ProductStockLowEvent>().Should().ContainSingle().Which.Remaining.Should().Be(0);
    }

    [Fact]
    public void Restocking_ADishThatRanOut_PutsItBackOnSale()
    {
        var product = new ProductBuilder().Build();
        product.SetStock(0);
        product.IsAvailable.Should().BeFalse();

        product.SetStock(8);

        product.IsAvailable.Should().BeTrue();
        product.StockQuantity.Should().Be(8);
    }

    [Fact]
    public void Restocking_ADishTakenOffSaleWithStockLeft_KeepsItOff()
    {
        var product = new ProductBuilder().Build();
        product.SetStock(8);
        product.SetAvailability(false);

        product.SetStock(20);

        product.IsAvailable.Should().BeFalse();
    }

    [Fact]
    public void ClearingTheStock_StopsCountingIt()
    {
        var product = new ProductBuilder().Build();
        product.SetStock(8);

        product.SetStock(null);

        product.StockTracking.Should().BeFalse();
        product.StockQuantity.Should().BeNull();
        product.IsAvailable.Should().BeTrue();
    }
}
