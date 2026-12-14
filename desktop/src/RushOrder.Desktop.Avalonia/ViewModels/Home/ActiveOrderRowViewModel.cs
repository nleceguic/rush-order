using CommunityToolkit.Mvvm.ComponentModel;
using RushOrder.Desktop.Avalonia.Controls;
using RushOrder.Desktop.Core.Analytics;

namespace RushOrder.Desktop.Avalonia.ViewModels.Home;

/// <summary>One line of "Pedidos en curso". Updated in place on each refresh, so the row does not
/// flicker, and its time moves with the clock between refreshes.</summary>
public sealed partial class ActiveOrderRowViewModel : ObservableObject
{
    [ObservableProperty] private string _number = "";
    [ObservableProperty] private string _table = "";
    [ObservableProperty] private string _dishes = "";
    [ObservableProperty] private StatusKind _statusKind;
    [ObservableProperty] private string _elapsedText = "";
    [ObservableProperty] private bool _isLate;

    public Guid Id { get; }
    public ActiveOrder Order { get; private set; }

    public ActiveOrderRowViewModel(ActiveOrder order, int targetMinutes, DateTimeOffset now)
    {
        Id = order.Id;
        Order = order;
        Update(order, targetMinutes, now);
    }

    public void Update(ActiveOrder order, int targetMinutes, DateTimeOffset now)
    {
        Order = order;
        Number = order.OrderNumber;
        Table = order.TableName;
        Dishes = HomeFormat.Dishes(order.Items);
        StatusKind = KindOf(order.Status);
        Tick(targetMinutes, now);
    }

    public void Tick(int targetMinutes, DateTimeOffset now)
    {
        var elapsed = now - Order.PlacedAt;
        ElapsedText = HomeFormat.Minutes(elapsed);
        IsLate = IsOwedByKitchen(Order.Status) && elapsed > TimeSpan.FromMinutes(targetMinutes);
    }

    /// <summary>The kitchen owes an order until it is ready; after that a wait is not its delay.</summary>
    public static bool IsOwedByKitchen(string status) => status is "Pending" or "Confirmed" or "Preparing";

    public static StatusKind KindOf(string status) => status switch
    {
        // A confirmed order is still waiting to be sent to the kitchen, as on the orders board.
        "Pending" or "Confirmed" => StatusKind.New,
        "Preparing" => StatusKind.Cooking,
        "Ready" => StatusKind.Ready,
        _ => StatusKind.Served,
    };
}
