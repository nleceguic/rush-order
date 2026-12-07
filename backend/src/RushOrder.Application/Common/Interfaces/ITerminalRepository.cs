using RushOrder.Domain.Entities;

namespace RushOrder.Application.Common.Interfaces;

public interface ITerminalRepository : IRepository<Terminal>
{
    Task<IReadOnlyList<Terminal>> GetByRestaurantAsync(Guid restaurantId, CancellationToken cancellationToken = default);
}
