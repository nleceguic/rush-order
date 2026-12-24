using Avalonia.Headless.XUnit;
using RushOrder.Desktop.Avalonia.Audio;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Avalonia.Tests.ViewModels.Orders;
using RushOrder.Desktop.Avalonia.ViewModels;
using RushOrder.Desktop.Avalonia.ViewModels.Kitchen;
using RushOrder.Desktop.Avalonia.ViewModels.Shell;
using RushOrder.Desktop.Core.Hubs;
using Xunit;
using static RushOrder.Desktop.Avalonia.Tests.Support.KitchenHarness;

namespace RushOrder.Desktop.Avalonia.Tests.ViewModels.Kitchen;

public class KitchenViewModelTests
{
    private static readonly OrderReceivedPayload NewOrder = new(
        Guid.NewGuid(), "#1", TestServices.RestaurantId, Guid.NewGuid(), "Mesa 12", "Pending", "QR", [], 0, "EUR", null, TestServices.Now);

    [AvaloniaFact]
    public async Task The_header_counts_the_queue_and_names_the_station()
    {
        using var app = new KitchenHarness();
        app.Show(Ticket(Guid.NewGuid(), 5), Ticket(Guid.NewGuid(), 2));

        var kitchen = await app.KitchenAsync();

        Assert.Equal(("Cocina · Todas las partidas", "2", "14:20", "12:00"),
            (kitchen.Title, kitchen.QueueText, kitchen.AverageText, kitchen.ClockText));
        Assert.Equal(["Menos de 10 min", "10 a 18 min", "Más de 18 min"],
            [kitchen.OnTimeLegend, kitchen.WarningLegend, kitchen.LateLegend]);
        Assert.Equal(["05:00", "02:00"], kitchen.Tickets.Select(t => t.TimerText));
        Assert.Equal(["1", "2"], kitchen.Tickets.Select(t => t.Shortcut));
        Assert.Equal(("Mesa 12", "#0846 · Sala"), (kitchen.Tickets[0].TableName, kitchen.Tickets[0].Meta));
    }

    [AvaloniaTheory]
    [InlineData(9, WaitLevel.OnTime)]
    [InlineData(10, WaitLevel.Warning)]
    [InlineData(18, WaitLevel.Warning)]
    [InlineData(19, WaitLevel.Late)]
    public async Task The_wait_decides_the_colour_of_a_ticket(int minutes, WaitLevel expected)
    {
        using var app = new KitchenHarness();
        app.Show(Ticket(Guid.NewGuid(), minutes));

        Assert.Equal(expected, (await app.KitchenAsync()).Tickets.Single().Level);
    }

    [AvaloniaFact]
    public async Task A_ticket_turns_late_as_time_passes()
    {
        using var app = new KitchenHarness();
        app.Show(Ticket(Guid.NewGuid(), 2));
        var kitchen = await app.KitchenAsync();

        app.Services.Time.Advance(TimeSpan.FromSeconds(62 * 60 + 5));
        kitchen.Tick();

        Assert.Equal((WaitLevel.Late, "1:04:05"), (kitchen.Tickets[0].Level, kitchen.Tickets[0].TimerText));
    }

    [AvaloniaFact]
    public async Task A_station_sees_its_own_dishes_and_who_cooks_the_rest()
    {
        using var app = new KitchenHarness();
        app.Preferences.Save(app.Preferences.Current with { KitchenStationId = Hot });
        app.Show(
            Ticket(Guid.NewGuid(), lines: [Line("Entrecot", Mains), Line("Gazpacho", Starters), Line("Agua", Drinks)]),
            Ticket(Guid.NewGuid(), lines: [Line("Croquetas", Starters)]),
            Ticket(Guid.NewGuid(), lines: [Line("Retirado de la carta", null)]));

        var kitchen = await app.KitchenAsync();

        Assert.Equal("Cocina · Caliente", kitchen.Title);
        Assert.Equal([["Entrecot"], ["Retirado de la carta"]], kitchen.Tickets.Select(t => t.Lines.Select(l => l.Name).ToArray()));
        Assert.Equal(["También en: Fría", null], kitchen.Tickets.Select(t => t.OtherStations));
        Assert.Equal("2", kitchen.QueueText);
    }

    [AvaloniaFact]
    public async Task A_station_that_was_deleted_falls_back_to_every_dish()
    {
        using var app = new KitchenHarness();
        app.Preferences.Save(app.Preferences.Current with { KitchenStationId = Guid.NewGuid() });
        app.Show(Ticket(Guid.NewGuid()));

        var kitchen = await app.KitchenAsync();

        Assert.Equal("Cocina · Todas las partidas", kitchen.Title);
        Assert.Single(kitchen.Tickets);
    }

    [AvaloniaFact]
    public async Task Striking_every_dish_changes_the_button_and_survives_a_reload()
    {
        using var app = new KitchenHarness();
        var ticket = Ticket(Guid.NewGuid(), lines: [Line("Entrecot", Mains), Line("Bravas", Mains)]);
        app.Show(ticket);
        var kitchen = await app.KitchenAsync();
        var requests = app.Api.Requests.Count;

        kitchen.Tickets[0].Lines[0].ToggleCommand.Execute(null);
        Assert.Equal("Listo", kitchen.Tickets[0].ReadyLabel);
        kitchen.Tickets[0].Lines[1].ToggleCommand.Execute(null);
        Assert.Equal("Listo · avisar a sala", kitchen.Tickets[0].ReadyLabel);
        Assert.Equal(requests, app.Api.Requests.Count);

        await kitchen.RefreshAsync();
        Assert.True(kitchen.Tickets[0].AllDone);

        kitchen.Tickets[0].Lines[0].ToggleCommand.Execute(null);
        Assert.False(kitchen.Tickets[0].AllDone);
    }

    [AvaloniaFact]
    public async Task The_next_shift_finds_the_dishes_already_struck()
    {
        using var app = new KitchenHarness();
        app.Show(Ticket(Guid.NewGuid(), lines: [Line("Entrecot", Mains)]));
        var leaving = await app.KitchenAsync();
        leaving.Tickets[0].Lines[0].ToggleCommand.Execute(null);
        leaving.Dispose();

        Assert.True((await app.KitchenAsync()).Tickets[0].AllDone);
    }

    [AvaloniaFact]
    public async Task One_more_of_a_struck_dish_is_owed_again()
    {
        using var app = new KitchenHarness();
        Guid order = Guid.NewGuid(), line = Guid.NewGuid();
        app.Show(Ticket(order, lines: [Line("Croquetas", Mains, 1, id: line)]));
        var kitchen = await app.KitchenAsync();
        kitchen.Tickets[0].Lines[0].ToggleCommand.Execute(null);

        app.Show(Ticket(order, lines: [Line("Croquetas", Mains, 2, id: line)]));
        await kitchen.RefreshAsync();

        Assert.Equal(("2×", false), (kitchen.Tickets[0].Lines[0].Quantity, kitchen.Tickets[0].Lines[0].IsDone));
        Assert.False(kitchen.Tickets[0].AllDone);
    }

    [AvaloniaTheory]
    [InlineData("Pending", new[] { "Confirmed", "Preparing", "Ready" })]
    [InlineData("Preparing", new[] { "Ready" })]
    public async Task Listo_takes_the_order_to_ready(string status, string[] expected)
    {
        using var app = new KitchenHarness();
        var id = Guid.NewGuid();
        app.Show(Ticket(id, status: status));
        var sent = app.Api.Capture($"api/v1/orders/{id}/status", OrdersScreenData.NoContent);
        var kitchen = await app.KitchenAsync();
        app.Show([], [Recallable(id)]);

        await kitchen.MarkReadyCommand.ExecuteAsync(kitchen.Tickets[0]);

        Assert.Equal(expected, sent.Select(b => b.GetProperty("status").GetString()));
        Assert.True(kitchen.IsEmpty);
        Assert.Null(kitchen.ActionError);
        Assert.True(kitchen.RecallCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task A_refused_Listo_keeps_the_ticket_and_says_why()
    {
        using var app = new KitchenHarness();
        var id = Guid.NewGuid();
        app.Show(Ticket(id, status: "Preparing"));
        app.Api.On($"api/v1/orders/{id}/status", _ => OrdersScreenData.Refused("order.invalid_transition"));
        var kitchen = await app.KitchenAsync();

        await kitchen.MarkReadyCommand.ExecuteAsync(kitchen.Tickets[0]);

        Assert.Equal("Mesa 12: Alguien ya ha cambiado este pedido.", kitchen.ActionError);
        Assert.False(Assert.Single(kitchen.Tickets).IsBusy);
    }

    [AvaloniaFact]
    public async Task The_last_ticket_can_be_recalled_until_its_time_runs_out()
    {
        using var app = new KitchenHarness();
        var id = Guid.NewGuid();
        app.Show([], [Recallable(id, 90)]);
        var recalls = app.Api.Capture($"api/v1/orders/{id}/recall", OrdersScreenData.NoContent);
        var kitchen = await app.KitchenAsync();
        Assert.Equal("Recuperar último ticket · Mesa 12 (01:30)", kitchen.RecallText);

        app.Show(Ticket(id, status: "Preparing"));
        await kitchen.RecallCommand.ExecuteAsync(null);
        Assert.Single(kitchen.Tickets);
        Assert.False(kitchen.CanRecall);

        app.Show([], [Recallable(id, 90)]);
        await kitchen.RefreshAsync();
        app.Services.Time.Advance(TimeSpan.FromSeconds(90));
        kitchen.Tick();
        Assert.False(kitchen.RecallCommand.CanExecute(null));
        Assert.Equal("Recuperar último ticket", kitchen.RecallText);
    }

    [AvaloniaFact]
    public async Task A_station_only_recalls_tickets_with_its_dishes()
    {
        using var app = new KitchenHarness();
        app.Preferences.Save(app.Preferences.Current with { KitchenStationId = Cold });
        app.Show([], [Recallable(Guid.NewGuid(), categoryId: Mains)]);

        Assert.False((await app.KitchenAsync()).CanRecall);
    }

    [AvaloniaFact]
    public async Task A_new_order_sounds_at_the_chosen_volume_but_the_ones_already_there_do_not()
    {
        using var app = new KitchenHarness();
        app.Preferences.Save(app.Preferences.Current with { SoundVolume = 40 });
        var first = Ticket(Guid.NewGuid());
        app.Show(first);
        var kitchen = await app.KitchenAsync();
        Assert.Empty(app.Sound.Volumes);

        var recalled = Ticket(Guid.NewGuid());
        app.Show(first, recalled);
        await kitchen.OnOrderReceived(NewOrder);
        Assert.Equal([40], app.Sound.Volumes);

        // Neither a reload nor a ticket that comes back is news.
        app.Show(first);
        await kitchen.RefreshAsync();
        app.Show(first, recalled);
        await kitchen.RefreshAsync();
        Assert.Single(app.Sound.Volumes);
    }

    [AvaloniaFact]
    public async Task A_kitchen_screen_the_terminal_silenced_does_not_sound()
    {
        using var app = new KitchenHarness();
        app.Preferences.Save(app.Preferences.Current with { SilentScreens = [Routes.Kitchen] });
        var first = Ticket(Guid.NewGuid());
        app.Show(first);
        var kitchen = await app.KitchenAsync();

        app.Show(first, Ticket(Guid.NewGuid()));
        await kitchen.OnOrderReceived(NewOrder);

        Assert.Empty(app.Sound.Volumes);
    }

    [AvaloniaFact]
    public async Task More_of_a_dish_on_a_ticket_already_there_sounds_and_one_taken_off_does_not()
    {
        using var app = new KitchenHarness();
        Guid order = Guid.NewGuid(), croquetas = Guid.NewGuid(), bravas = Guid.NewGuid();
        app.Show(Ticket(order, lines: [Line("Croquetas", Mains, 1, id: croquetas), Line("Bravas", Mains, 1, id: bravas)]));
        var kitchen = await app.KitchenAsync();

        app.Show(Ticket(order, lines: [Line("Croquetas", Mains, 1, id: croquetas)]));
        await kitchen.OnOrderItemsChanged(order.ToString());
        Assert.Empty(app.Sound.Volumes);

        app.Show(Ticket(order, lines: [Line("Croquetas", Mains, 2, id: croquetas)]));
        await kitchen.OnOrderItemsChanged(order.ToString());
        Assert.Single(app.Sound.Volumes);
        Assert.Equal("2×", kitchen.Tickets[0].Lines[0].Quantity);
    }

    [AvaloniaFact]
    public async Task Nothing_sounds_for_another_stations_dishes_or_away_from_the_kitchen()
    {
        using var app = new KitchenHarness();
        app.Preferences.Save(app.Preferences.Current with { KitchenStationId = Cold });
        var kitchen = await app.KitchenAsync();

        app.Show(Ticket(Guid.NewGuid(), lines: [Line("Entrecot", Mains)]));
        await kitchen.OnOrderReceived(NewOrder);
        app.Services.Navigation.NavigateTo(Routes.Home);
        app.Show(Ticket(Guid.NewGuid(), lines: [Line("Gazpacho", Starters)]));
        await kitchen.OnOrderReceived(NewOrder);

        Assert.Empty(app.Sound.Volumes);
    }

    [AvaloniaFact]
    public async Task Losing_the_network_keeps_the_tickets_and_says_they_may_be_old()
    {
        using var app = new KitchenHarness();
        app.Show(Ticket(Guid.NewGuid()));
        var kitchen = await app.KitchenAsync();

        app.Api.Unreachable = true;
        await kitchen.RefreshAsync();
        Assert.Single(kitchen.Tickets);
        Assert.Equal(WidgetLoadState.Ready, kitchen.State);
        Assert.Equal("Sin conexión. Los tickets pueden no estar al día; lo que marques se enviará cuando vuelva.", kitchen.StaleMessage);

        app.Api.Unreachable = false;
        await kitchen.RefreshAsync();
        Assert.Null(kitchen.StaleMessage);
    }

    [AvaloniaFact]
    public async Task Opening_it_without_network_shows_the_offline_state()
    {
        using var app = new KitchenHarness();
        app.Api.Unreachable = true;

        Assert.Equal(WidgetLoadState.Offline, (await app.KitchenAsync()).State);
    }

    [AvaloniaFact]
    public async Task The_bump_bar_selects_by_number_and_bumps_once()
    {
        using var app = new KitchenHarness();
        Guid first = Guid.NewGuid(), second = Guid.NewGuid();
        app.Show(Ticket(first, status: "Preparing"), Ticket(second, status: "Preparing"));
        var sent = app.Api.Capture($"api/v1/orders/{second}/status", OrdersScreenData.NoContent);
        var kitchen = await app.KitchenAsync();

        Assert.False(kitchen.BumpSelected());
        Assert.False(kitchen.SelectTicket(3));
        Assert.True(kitchen.SelectTicket(1));
        Assert.True(kitchen.SelectTicket(2));
        Assert.Equal([false, true], kitchen.Tickets.Select(t => t.IsSelected));

        app.Show(Ticket(first, status: "Preparing"));
        Assert.True(kitchen.BumpSelected());
        Assert.False(kitchen.BumpSelected());
        await Eventually.UntilAsync(() => kitchen.Tickets.Count == 1);
        Assert.Single(sent);
    }

    [Theory]
    [InlineData(100, 28000)]
    [InlineData(50, 14000)]
    [InlineData(0, 0)]
    public void The_beep_is_as_loud_as_the_volume(int volume, int peak)
    {
        var wav = BeepWav.NewOrder(volume);

        Assert.Equal("RIFF"u8.ToArray(), wav[..4]);
        Assert.Equal(wav.Length - 8, BitConverter.ToInt32(wav, 4));
        Assert.Equal(wav.Length - 44, BitConverter.ToInt32(wav, 40));
        var loudest = Enumerable.Range(0, (wav.Length - 44) / 2).Max(i => Math.Abs((int)BitConverter.ToInt16(wav, 44 + i * 2)));
        Assert.InRange(loudest, peak * 0.99, peak);
    }

    // ── Updates on a screen that never signs out ─────────────────────────────

    private static async Task<int[]> WithDownloadedUpdateAsync(KitchenHarness app)
    {
        app.Updater.Available = "1.1.0";
        await app.Updates.FetchAsync(CancellationToken.None);
        var requested = new int[1];
        app.Updates.InstallDuringShiftRequested += () => requested[0]++;
        return requested;
    }

    [AvaloniaFact]
    public async Task A_quiet_kitchen_warns_before_installing_an_update_and_a_ticket_stops_it()
    {
        using var app = new KitchenHarness();
        var requested = await WithDownloadedUpdateAsync(app);
        var kitchen = await app.KitchenAsync();
        kitchen.Tick();
        Assert.Null(kitchen.Update.Notice);

        app.Services.Time.Advance(QuietUpdateViewModel.QuietFor);
        kitchen.Tick();
        Assert.Contains("en 60 s", kitchen.Update.Notice);

        // An order comes in during the countdown: nothing restarts with a ticket on screen.
        app.Show(Ticket(Guid.NewGuid()));
        await kitchen.RefreshAsync();
        Assert.Null(kitchen.Update.Notice);
        app.Services.Time.Advance(QuietUpdateViewModel.Warning * 2);
        kitchen.Tick();
        Assert.Equal(0, requested[0]);

        // Once it is cooked, the screen has to be quiet for the whole spell again.
        app.Show();
        await kitchen.RefreshAsync();
        app.Services.Time.Advance(QuietUpdateViewModel.QuietFor - TimeSpan.FromSeconds(1));
        kitchen.Tick();
        Assert.Null(kitchen.Update.Notice);
        app.Services.Time.Advance(TimeSpan.FromSeconds(1));
        kitchen.Tick();
        Assert.NotNull(kitchen.Update.Notice);

        app.Services.Time.Advance(QuietUpdateViewModel.Warning - TimeSpan.FromSeconds(1));
        kitchen.Tick();
        Assert.Contains("en 1 s", kitchen.Update.Notice);
        Assert.Equal(0, requested[0]);
        app.Services.Time.Advance(TimeSpan.FromSeconds(1));
        kitchen.Tick();
        Assert.Equal(1, requested[0]);
    }

    [AvaloniaFact]
    public async Task The_kitchen_can_put_the_update_off_for_another_quiet_spell()
    {
        using var app = new KitchenHarness();
        var requested = await WithDownloadedUpdateAsync(app);
        var kitchen = await app.KitchenAsync();
        kitchen.Tick();
        app.Services.Time.Advance(QuietUpdateViewModel.QuietFor);
        kitchen.Tick();

        kitchen.Update.PostponeCommand.Execute(null);
        Assert.Null(kitchen.Update.Notice);
        app.Services.Time.Advance(QuietUpdateViewModel.Warning);
        kitchen.Tick();

        Assert.Null(kitchen.Update.Notice);
        Assert.Equal(0, requested[0]);
    }

    [AvaloniaFact]
    public async Task Someone_else_on_the_kitchen_screen_gets_the_update_when_their_shift_ends()
    {
        using var app = new KitchenHarness();
        app.Services.SignedInAs("Manager");
        var requested = await WithDownloadedUpdateAsync(app);
        var kitchen = await app.KitchenAsync();
        kitchen.Tick();

        app.Services.Time.Advance(QuietUpdateViewModel.QuietFor + QuietUpdateViewModel.Warning);
        kitchen.Tick();

        Assert.Null(kitchen.Update.Notice);
        Assert.Equal(0, requested[0]);
    }
}
