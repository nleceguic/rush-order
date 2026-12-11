using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;

namespace RushOrder.Application.Orders;

/// <summary>Keeps the stock of the dishes that track it in step with the orders: taken when a dish
/// is ordered, given back when it is taken off an order the kitchen has not started.</summary>
internal static class OrderStock
{
    public const string OutOfStockCode = "order.out_of_stock";

    public static async Task TakeAsync(IProductRepository products, Guid productId, int quantity, CancellationToken ct)
    {
        // Tracked, so two lines of the same dish draw on the same count.
        var product = await products.GetByIdAsync(productId, ct);
        if (product is not { StockTracking: true }) return;

        if ((product.StockQuantity ?? 0) < quantity)
            throw new BusinessRuleException(
                $"Only {product.StockQuantity ?? 0} left of '{product.Name}'.", OutOfStockCode);
        product.AdjustStock(-quantity);
        await products.UpdateAsync(product, ct);
    }

    public static async Task ReturnAsync(IProductRepository products, IEnumerable<OrderItem> items, CancellationToken ct)
    {
        foreach (var dish in items.GroupBy(i => i.ProductId))
        {
            var product = await products.GetByIdAsync(dish.Key, ct);
            if (product is not { StockTracking: true }) continue;
            product.AdjustStock(dish.Sum(i => i.Quantity));
            await products.UpdateAsync(product, ct);
        }
    }
}
