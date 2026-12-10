namespace RushOrder.Desktop.Avalonia.Controls;

/// <summary>Order and table states as the staff read them. Seven colour pairs in the tokens:
/// a free table shares the "ready" colours and a table asking for the bill shares "cooking".</summary>
public enum StatusKind
{
    New,
    Cooking,
    Ready,
    Served,
    Late,
    Free,
    BillRequested,
    Booked,
    Cleaning,
}
