namespace RushOrder.Application.Common.Interfaces;

/// <summary>The table session behind the current request, when a guest is the caller.</summary>
public interface IQrSessionContext
{
    /// <summary>True when the request is authenticated with a table session token.</summary>
    bool IsGuest { get; }

    /// <summary>The table the session was issued for; null for staff and anonymous requests.</summary>
    Guid? TableId { get; }
}
