using RushOrder.Desktop.Avalonia.ViewModels.Orders;
using RushOrder.Desktop.Core.Orders;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.ViewModels.Orders;

public class OrderCardViewModelTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 0, 14, 0, TimeSpan.FromHours(1));

    private static BoardOrderDto Order(string number, bool unsent) => new(
        Guid.NewGuid(), number, Guid.NewGuid(), "Mesa 4", null, OrderStatus.Pending, "Manual", null,
        8.00m, "EUR", false, Now, Now, [], unsent);

    [Fact]
    public void A_numbered_order_still_to_be_sent_reads_with_its_number()
    {
        var card = new OrderCardViewModel(Order("#2026-0130", unsent: true), Now, 18);

        Assert.StartsWith("Mesa 4, pedido #2026-0130 sin enviar, ", card.AccessibleName);
    }

    // An order placed without the network has no number until the server gives it one.
    [Fact]
    public void An_order_placed_offline_reads_as_a_new_order_without_a_blank_number()
    {
        var card = new OrderCardViewModel(Order("", unsent: true), Now, 18);

        Assert.StartsWith("Mesa 4, pedido nuevo sin enviar, ", card.AccessibleName);
    }
}
