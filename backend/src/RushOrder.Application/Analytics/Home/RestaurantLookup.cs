using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;

namespace RushOrder.Application.Analytics.Home;

internal static class RestaurantLookup
{
    /// <summary>The restaurant, read through the tenant filter: another tenant's id is not found.</summary>
    public static async Task<Restaurant> GetRequiredAsync(
        this IRestaurantRepository restaurants, Guid restaurantId, CancellationToken cancellationToken) =>
        await restaurants.GetByIdAsync(restaurantId, cancellationToken)
        ?? throw new NotFoundException(nameof(Restaurant), restaurantId);
}
