using Microsoft.EntityFrameworkCore;
using RushOrder.Application.Common.Interfaces;

namespace RushOrder.Infrastructure.Persistence;

public sealed class TableQrResolver : ITableQrResolver
{
    private readonly AppDbContext _context;

    public TableQrResolver(AppDbContext context) => _context = context;

    // resolve_table_by_qr_code is SECURITY DEFINER: it reads "tables" as the schema owner, so it
    // finds the row before any tenant is set. It returns ids only, for an exact code match.
    public async Task<QrTableReference?> ResolveAsync(string qrCode, CancellationToken cancellationToken = default)
        => await _context.Database
            .SqlQuery<QrTableReference>(
                $"""SELECT tenant_id AS "TenantId", restaurant_id AS "RestaurantId", table_id AS "TableId" FROM resolve_table_by_qr_code({qrCode})""")
            .FirstOrDefaultAsync(cancellationToken);
}
