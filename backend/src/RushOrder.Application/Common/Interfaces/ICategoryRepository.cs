using RushOrder.Domain.Entities;

namespace RushOrder.Application.Common.Interfaces;

public interface ICategoryRepository : IRepository<Category>
{
    Task<IReadOnlyList<Category>> GetByRestaurantAsync(Guid restaurantId, CancellationToken cancellationToken = default);
    /// <summary>The categories guests see: neither hidden nor deleted.</summary>
    Task<IReadOnlyList<Category>> GetByRestaurantPublicAsync(Guid restaurantId, CancellationToken cancellationToken = default);
    /// <summary>Whether guests see this category, and so can order from it.</summary>
    Task<bool> IsOnPublicMenuAsync(Guid categoryId, CancellationToken cancellationToken = default);
}
