namespace RushOrder.Application.Common.Interfaces;

/// <summary>
/// Tells the guests at a table that their bill changed: a payment started, went through, failed
/// or was dropped. Delivered once the change is committed, so a phone that reads the bill again
/// on hearing it finds the new state.
/// </summary>
public interface IBillNotifier
{
    void BillChanged(Guid tableId);
}
