using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Common.Security;

namespace RushOrder.Infrastructure.Services;

public sealed class QrSessionContext : IQrSessionContext
{
    public bool IsGuest { get; }
    public Guid? TableId { get; }

    public QrSessionContext(IHttpContextAccessor httpContextAccessor)
    {
        var user = httpContextAccessor.HttpContext?.User;
        if (user?.Identity?.IsAuthenticated != true
            || user.FindFirstValue(QrSessionClaims.TokenUse) != QrSessionClaims.TokenUseValue)
            return;

        IsGuest = true;
        if (Guid.TryParse(user.FindFirstValue(QrSessionClaims.TableId), out var tableId))
            TableId = tableId;
    }
}
