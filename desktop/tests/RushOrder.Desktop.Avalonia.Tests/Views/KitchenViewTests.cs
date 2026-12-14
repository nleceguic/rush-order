using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Avalonia.Views.Kitchen;
using Xunit;
using static RushOrder.Desktop.Avalonia.Tests.Support.KitchenHarness;

namespace RushOrder.Desktop.Avalonia.Tests.Views;

public class KitchenViewTests
{
    private static object Waiting(TimeSpan waited, string orderNumber, string tableName) => new
    {
        id = Guid.NewGuid(), orderNumber, tableName, status = "Pending", source = "Manual", notes = (string?)null,
        placedAt = TestServices.Now - waited,
        lines = new[] { Line("Entrecot", Mains, 2) },
    };

    [AvaloniaFact]
    public async Task The_timer_never_runs_over_the_order_number_or_out_of_the_ticket()
    {
        using var app = new KitchenHarness();
        app.Show(
            Waiting(new TimeSpan(0, 9, 59), "#2026-0846", "Mesa 12"),
            Waiting(new TimeSpan(0, 59, 59), "#2026-0847", "Mesa 12"),
            Waiting(new TimeSpan(8, 41, 26), "#2026-0002", "Mesa 4"));
        var kitchen = await app.KitchenAsync();

        // The narrowest a ticket gets: one column at the grid's minimum width.
        var window = new Window { Width = 320, Height = 1600, Content = new KitchenView { DataContext = kitchen } };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["09:59", "59:59", "8:41:26"], kitchen.Tickets.Select(t => t.TimerText));
        var texts = window.GetVisualDescendants().OfType<TextBlock>().ToList();
        var cards = window.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("ticket")).ToList();
        Assert.Equal(3, cards.Count);

        foreach (var (ticket, card) in kitchen.Tickets.Zip(cards))
        {
            var timer = Bounds(texts.Single(t => t.Text == ticket.TimerText), window);
            var meta = Bounds(texts.Single(t => t.Text == ticket.Meta), window);
            var title = Bounds(texts.Single(t => t.Text == ticket.TableName && card.IsVisualAncestorOf(t)), window);
            var cardBounds = Bounds(card, window);

            Assert.False(timer.Intersects(meta), $"{ticket.TimerText} runs over {ticket.Meta}");
            Assert.False(timer.Intersects(title), $"{ticket.TimerText} runs over {ticket.TableName}");
            Assert.True(cardBounds.Contains(timer), $"{ticket.TimerText} runs out of the ticket");
        }
    }

    private static Rect Bounds(Visual visual, Visual relativeTo)
    {
        var topLeft = visual.TranslatePoint(new Point(0, 0), relativeTo)!.Value;
        return new Rect(topLeft, visual.Bounds.Size);
    }
}
