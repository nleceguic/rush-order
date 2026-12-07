using Microsoft.EntityFrameworkCore;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;

namespace RushOrder.Infrastructure.Persistence.Repositories;

public sealed class TableServiceRequestRepository : Repository<TableServiceRequest>, ITableServiceRequestRepository
{
    public TableServiceRequestRepository(AppDbContext context) : base(context) { }

    public async Task<TableServiceRequest?> GetOpenByTableAsync(
        Guid tenantId,
        Guid tableId,
        TableServiceRequestType type,
        CancellationToken cancellationToken = default)
        => await DbSet
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(r => r.TenantId == tenantId
                && r.TableId == tableId
                && r.Type == type
                && r.Status != TableServiceRequestStatus.Resolved,
                cancellationToken);

    public async Task<IReadOnlyList<TableServiceRequest>> GetOpenByRestaurantAsync(
        Guid restaurantId,
        CancellationToken cancellationToken = default)
        => await DbSet
            .AsNoTracking()
            .Where(r => r.RestaurantId == restaurantId && r.Status != TableServiceRequestStatus.Resolved)
            .OrderBy(r => r.CreatedAt)
            .ToListAsync(cancellationToken);
}
