using System.Net;
using System.Net.Sockets;
using System.Text;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Core.Orders;
using RushOrder.Desktop.Core.Payments;
using RushOrder.Desktop.Core.Printing;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.Core;

public class PrintingTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 11, 21, 5, 0, TimeSpan.FromHours(1));
    private static readonly PrinterConfig Till = new(PrinterKind.Network, Host: "10.0.0.5", Columns: PrinterConfig.NarrowPaper);

    private static TicketDto Ticket(decimal tip = 3m) => new(
        "El Rincón", "910000000", At, [new TicketItemDto("Jamón ibérico", 2, 17m), new TicketItemDto("Café", 1, 5m)],
        20m, 2m, 0.10m, 0m, tip, 22m + tip, "EUR",
        new TicketIssuerDto("T-2026-000123", "El Rincón, S.L.", "B12345674", "Calle Mayor 42", "Mesa 4", "Efectivo"));

    /// <summary>The words on the paper: what is left without the commands.</summary>
    private static string[] Paper(byte[] data)
    {
        var text = new List<byte>();
        for (var i = 0; i < data.Length; i++)
        {
            var skip = (data[i], i + 1 < data.Length ? (char)data[i + 1] : ' ') switch
            {
                (0x1B, '@') => 2,
                (0x1B, _) => 3,
                (0x1D, 'V') => 4,
                (0x1D, _) => 3,
                _ => 0,
            };
            if (skip == 0) text.Add(data[i]);
            else i += skip - 1;
        }
        return Encoding.GetEncoding(858).GetString([.. text]).Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }

    static PrintingTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    [Fact]
    public void A_kitchen_slip_is_these_bytes()
    {
        var slip = new KitchenSlip("Mesa 4", "#7", null, At, [new KitchenLine(2, "Café", [], null)], null);

        byte[] expected =
        [
            0x1B, 0x40,                         // start clean
            0x1B, 0x74, 19,                     // code page 858
            0x1B, 0x61, 1,                      // centred
            0x1B, 0x45, 1, 0x1D, 0x21, 0x11,    // bold and big
            .. "Mesa 4\n"u8,
            0x1D, 0x21, 0x00, 0x1B, 0x45, 0,    // normal again
            .. "#7 - 21:05\n"u8,
            0x1B, 0x61, 0,                      // to the left
            .. "--------------------------------\n"u8,
            0x1B, 0x45, 1, 0x1D, 0x21, 0x01,    // bold and tall
            .. "2 x Caf"u8, 0x82, 0x0A,         // é in code page 858
            0x1D, 0x21, 0x00, 0x1B, 0x45, 0,
            .. "--------------------------------\n"u8,
            0x1B, 0x64, 4,                      // past the blade
            0x1D, 0x56, 66, 0,                  // cut
        ];
        Assert.Equal(expected, Tickets.Kitchen(slip, 32));
    }

    [Fact]
    public void A_ticket_has_the_issuer_the_VAT_and_the_tip_outside_it()
    {
        Assert.Equal(
        [
            "El Rincón",
            "El Rincón, S.L.",
            "NIF: B12345674",
            "Calle Mayor 42",
            "Tel. 910000000",
            "FACTURA SIMPLIFICADA",
            "Número             T-2026-000123",
            "Fecha           11/12/2026 21:05",
            "Mesa                      Mesa 4",
            "--------------------------------",
            "2 Jamón ibérico            17,00",
            "1 Café                      5,00",
            "--------------------------------",
            "Base imponible             20,00",
            "IVA 10%                     2,00",
            "Propina (sin IVA)           3,00",
            "TOTAL                    25,00 €",
            "Forma de pago           Efectivo",
            "IVA incluido en los precios",
            "Gracias por su visita",
        ], Paper(Tickets.Receipt(Ticket(), 32, isCopy: false)));
    }

    [Fact]
    public void A_copy_says_so_and_keeps_the_number()
    {
        var paper = Paper(Tickets.Receipt(Ticket(tip: 0), 48, isCopy: true));

        Assert.Contains("COPIA", paper);
        Assert.Contains(paper, l => l.EndsWith("T-2026-000123") && l.Length == 48);
        Assert.DoesNotContain(paper, l => l.StartsWith("Propina"));
    }

    [Fact]
    public void Long_names_wrap_and_the_price_stays_at_the_edge()
    {
        var ticket = Ticket() with { Items = [new TicketItemDto("Arroz meloso de carabineros con alioli suave", 1, 24.5m)] };

        var paper = Paper(Tickets.Receipt(ticket, 32, isCopy: false));

        Assert.All(paper, l => Assert.True(l.Length <= 32, l));
        Assert.Contains("1 Arroz meloso de", paper);
        Assert.Contains("  suave                    24,50", paper);
    }

    [Fact]
    public void A_note_cannot_command_the_printer()
    {
        var slip = new KitchenSlip("Mesa 4", "#7", "Fría", At, [new KitchenLine(1, "Flan", ["Con nata"], "sin \u001B@\u001DV azúcar 😀")], "Prisa");

        var data = Tickets.Kitchen(slip, 32);

        Assert.Equal(1, data.Zip(data.Skip(1)).Count(p => p == (0x1B, (byte)'@')));
        Assert.Equal(1, data.Zip(data.Skip(1)).Count(p => p == (0x1D, (byte)'V')));
        Assert.Contains("    * sin @V azúcar ??", Paper(data));
    }

    [Fact]
    public async Task A_network_printer_gets_every_byte()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var received = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync();
            using var all = new MemoryStream();
            await client.GetStream().CopyToAsync(all);
            return all.ToArray();
        }, TestContext.Current.CancellationToken);
        var data = Tickets.Test("Sala 1", At, 48);

        await new PrinterTransport().SendAsync(
            new PrinterConfig(PrinterKind.Network, Host: "127.0.0.1", Port: ((IPEndPoint)listener.LocalEndpoint).Port), data,
            TestContext.Current.CancellationToken);

        Assert.Equal(data, await received);
    }

    private static OrderItemDto Dish(Guid productId, string name) =>
        new(Guid.NewGuid(), productId, name, 5m, "EUR", 1, null, [], 5m);

    [Fact]
    public async Task Each_kitchen_printer_gets_the_dishes_of_its_station()
    {
        var services = new TestServices().SignedInAs("Waiter");
        Guid steak = Guid.NewGuid(), salad = Guid.NewGuid(), bread = Guid.NewGuid();
        services.Api.OnData(KitchenHarness.SettingsPath, KitchenHarness.Settings());
        services.Api.OnData(MenuHarness.ProductsPath, new[]
        {
            MenuHarness.Product(steak, KitchenHarness.Mains, "Entrecot", 20m),
            MenuHarness.Product(salad, KitchenHarness.Starters, "Ensalada", 9m),
        });
        services.Preferences.Save(services.Preferences.Current with
        {
            KitchenPrinters = [new(null, Till), new(KitchenHarness.Hot, Till), new(KitchenHarness.Cold, Till)],
        });

        var printed = await services.Printer().PrintKitchenAsync(
            "Mesa 4", "#1", [Dish(steak, "Entrecot"), Dish(salad, "Ensalada"), Dish(bread, "Pan")], null);

        Assert.True(printed);
        Assert.Equal(["Entrecot,Ensalada,Pan", "Entrecot,Pan", "Ensalada,Pan"], services.PrintedPaper.Sent.Select(s =>
            string.Join(',', Paper(s.Data).Where(l => l.StartsWith("1 x ")).Select(l => l[4..]))));
    }

    [Fact]
    public async Task A_station_with_nothing_to_cook_prints_nothing_and_a_dead_printer_is_told()
    {
        var services = new TestServices().SignedInAs("Waiter");
        var salad = Guid.NewGuid();
        services.Api.OnData(KitchenHarness.SettingsPath, KitchenHarness.Settings());
        services.Api.OnData(MenuHarness.ProductsPath, new[] { MenuHarness.Product(salad, KitchenHarness.Starters, "Ensalada", 9m) });
        services.Preferences.Save(services.Preferences.Current with { KitchenPrinters = [new(KitchenHarness.Hot, Till)] });

        Assert.True(await services.Printer().PrintKitchenAsync("Mesa 4", "#1", [Dish(salad, "Ensalada")], null));
        Assert.Empty(services.PrintedPaper.Sent);

        services.PrintedPaper.IsOff = true;
        Assert.False(await services.Printer().PrintKitchenAsync("Mesa 4", "#1", [Dish(Guid.NewGuid(), "Pan")], null));
    }
}
