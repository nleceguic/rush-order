using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Infrastructure.Persistence;

namespace RushOrder.Infrastructure.Services;

/// <summary>
/// Runs a background job once per tenant. A job has no request to say which tenant it serves, and
/// Row-Level Security shows the application role nothing without one, so each tenant gets its own
/// scope bound to it. One tenant failing does not stop the rest.
/// </summary>
internal static class TenantRuns
{
    public static async Task ForEachTenantAsync(
        IServiceScopeFactory scopes,
        Func<IServiceProvider, CancellationToken, Task> work,
        ILogger logger,
        CancellationToken ct)
    {
        List<Guid> tenantIds;
        await using (var scope = scopes.CreateAsyncScope())
        {
            // Tenants are not tenant-scoped, so the application role reads them without one bound.
            tenantIds = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Tenants
                .Select(t => t.Id)
                .ToListAsync(ct);
        }

        foreach (var tenantId in tenantIds)
        {
            await using var scope = scopes.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<ICurrentTenantService>().BindTenant(tenantId);
            try
            {
                await work(scope.ServiceProvider, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Background job failed for tenant {TenantId}", tenantId);
            }
        }
    }
}
