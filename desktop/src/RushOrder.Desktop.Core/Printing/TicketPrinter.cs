using System.Diagnostics;
using Microsoft.Extensions.Logging;
using RushOrder.Desktop.Core.Kitchen;
using RushOrder.Desktop.Core.Offline;
using RushOrder.Desktop.Core.Orders;
using RushOrder.Desktop.Core.Payments;
using RushOrder.Desktop.Core.Session;
using RushOrder.Desktop.Core.Storage;
using RushOrder.Desktop.Core.Terminals;

namespace RushOrder.Desktop.Core.Printing;

/// <summary>Opens a file in whatever program the machine has for it.</summary>
public interface IDocumentOpener
{
    void Open(string path);
}

public sealed class DocumentOpener : IDocumentOpener
{
    public void Open(string path) => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
}

/// <summary>Prints on the printers this terminal is set up with. A printer that fails is told with
/// false, never with an exception: whatever was being printed has already been done.</summary>
public sealed class TicketPrinter
{
    private static readonly TimeSpan PrinterTimeout = TimeSpan.FromSeconds(8);

    private readonly IPrinterTransport _transport;
    private readonly TerminalPreferencesStore _preferences;
    private readonly RestaurantGateway _gateway;
    private readonly PaymentsApiClient _payments;
    private readonly SessionState _session;
    private readonly AppDataPaths _paths;
    private readonly IDocumentOpener _opener;
    private readonly TimeProvider _time;
    private readonly ILogger<TicketPrinter> _logger;

    public TicketPrinter(
        IPrinterTransport transport, TerminalPreferencesStore preferences, RestaurantGateway gateway, PaymentsApiClient payments,
        SessionState session, AppDataPaths paths, IDocumentOpener opener, TimeProvider time, ILogger<TicketPrinter> logger)
    {
        _transport = transport;
        _preferences = preferences;
        _gateway = gateway;
        _payments = payments;
        _session = session;
        _paths = paths;
        _opener = opener;
        _time = time;
        _logger = logger;
    }

    public bool HasTicketPrinter => _preferences.Current.TicketPrinter?.IsReady() == true;

    public bool HasKitchenPrinter => KitchenPrinters.Any();

    private IEnumerable<KitchenPrinter> KitchenPrinters =>
        (_preferences.Current.KitchenPrinters ?? []).Where(p => p.Printer.IsReady());

    /// <summary>The order on every kitchen printer, each with the dishes of its station.</summary>
    /// <returns>Whether every one of them printed it.</returns>
    /// <param name="orderNumber">Empty for an order taken without the network.</param>
    public async Task<bool> PrintKitchenAsync(
        string tableName, string orderNumber, IReadOnlyList<OrderItemDto> dishes, string? notes)
    {
        var printers = KitchenPrinters.ToList();
        if (printers.Count == 0) return true;

        var stations = new List<KitchenStationDto>();
        var categories = new Dictionary<Guid, Guid>();
        if (printers.Any(p => p.StationId is not null) && _session.CurrentRestaurant?.Id is { } restaurantId)
        {
            if ((await _gateway.GetKitchenSettingsAsync(restaurantId)).Value is { } settings) stations.AddRange(settings.Stations);
            foreach (var product in (await _gateway.GetProductsAsync()).Value ?? []) categories[product.Id] = product.CategoryId;
        }

        var printed = await Task.WhenAll(printers.Select(PrintAsync));
        return printed.All(ok => ok);

        Task<bool> PrintAsync(KitchenPrinter printer)
        {
            var station = stations.FirstOrDefault(s => s.Id == printer.StationId);
            // A station that was taken away leaves its printer with the whole order, and a dish nobody is
            // known to cook goes to everyone: a repeated dish is seen, a missing one is not.
            var lines = dishes
                .Where(d => station is null || !categories.TryGetValue(d.ProductId, out var category) || station.CategoryIds.Contains(category))
                .Select(d => new KitchenLine(d.Quantity, d.Name, d.Modifiers, d.Notes))
                .ToList();
            if (lines.Count == 0) return Task.FromResult(true);

            var slip = new KitchenSlip(
                tableName, orderNumber.Length > 0 ? orderNumber : null, station?.Name, _time.GetLocalNow(), lines, notes);
            return SendAsync(printer.Printer, Tickets.Kitchen(slip, printer.Printer.Columns));
        }
    }

    /// <param name="isCopy">It was printed before.</param>
    public async Task<bool> PrintReceiptAsync(Guid paymentId, bool isCopy)
    {
        if (_preferences.Current.TicketPrinter is not { } printer || !printer.IsReady()) return false;
        var ticket = await _payments.GetTicketAsync(paymentId);
        return ticket.IsSuccess && await SendAsync(printer, Tickets.Receipt(ticket.Value!, printer.Columns, isCopy));
    }

    /// <summary>The ticket as a PDF, for a terminal without a printer or whose printer failed.</summary>
    public async Task<bool> OpenReceiptPdfAsync(Guid paymentId)
    {
        var pdf = await _payments.GetTicketPdfAsync(paymentId);
        if (!pdf.IsSuccess) return false;
        try
        {
            var folder = Directory.CreateDirectory(Path.Combine(_paths.Root, "tickets"));
            var path = Path.Combine(folder.FullName, $"{paymentId:N}.pdf");
            await File.WriteAllBytesAsync(path, pdf.Value!);
            _opener.Open(path);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "The ticket of payment {Payment} could not be opened", paymentId);
            return false;
        }
    }

    public Task<bool> PrintTestAsync(PrinterConfig printer, string terminalName) =>
        SendAsync(printer, Tickets.Test(terminalName, _time.GetLocalNow(), printer.Columns));

    public async Task<IReadOnlyList<string>> ListPrintersAsync()
    {
        try
        {
            using var timeout = new CancellationTokenSource(PrinterTimeout);
            return await _transport.ListAsync(timeout.Token);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "The installed printers could not be listed");
            return [];
        }
    }

    private async Task<bool> SendAsync(PrinterConfig printer, byte[] data)
    {
        try
        {
            using var timeout = new CancellationTokenSource(PrinterTimeout);
            await _transport.SendAsync(printer, data, timeout.Token);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not print on {Kind} {Printer}", printer.Kind, printer.Name ?? printer.Host);
            return false;
        }
    }
}
