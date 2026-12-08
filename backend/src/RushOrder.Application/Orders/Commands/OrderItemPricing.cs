using RushOrder.Application.Common.Exceptions;
using RushOrder.Domain.Entities;

namespace RushOrder.Application.Orders.Commands;

internal static class OrderItemPricing
{
    public const int MaxNotesLength = 140;
    public const int MaxOptionIds = 50;

    // A pick the product's option rules refuse is the guest's mistake, not a server fault.
    public static PricedSelection PriceFor(Product product, IReadOnlyList<Guid>? optionIds)
    {
        try
        {
            return product.PriceSelection(optionIds ?? []);
        }
        catch (InvalidOperationException ex)
        {
            throw new BusinessRuleException(ex.Message);
        }
    }
}
