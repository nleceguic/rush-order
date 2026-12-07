namespace RushOrder.Application.Common.Interfaces;

public static class QrSessionContextExtensions
{
    /// <summary>Staff may act on any table of their tenant; a guest only on the table they scanned.</summary>
    public static bool CanAccessTable(this IQrSessionContext session, Guid tableId) =>
        !session.IsGuest || session.TableId == tableId;
}
