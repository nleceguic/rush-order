using Microsoft.EntityFrameworkCore;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;

namespace RushOrder.Infrastructure.Persistence;

public sealed class TerminalResolver : ITerminalResolver
{
    private readonly AppDbContext _context;

    public TerminalResolver(AppDbContext context) => _context = context;

    // resolve_terminal_by_token_hash is SECURITY DEFINER, like resolve_table_by_qr_code: it reads
    // "terminals" before any tenant is set and returns ids only, for an unrevoked exact hash match.
    public async Task<TerminalReference?> ResolveAsync(string rawToken, CancellationToken cancellationToken = default)
    {
        var tokenHash = Terminal.HashToken(rawToken);
        return await _context.Database
            .SqlQuery<TerminalReference>(
                $"""SELECT tenant_id AS "TenantId", restaurant_id AS "RestaurantId", terminal_id AS "TerminalId" FROM resolve_terminal_by_token_hash({tokenHash})""")
            .FirstOrDefaultAsync(cancellationToken);
    }
}
