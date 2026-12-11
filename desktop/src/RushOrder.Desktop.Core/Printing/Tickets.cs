using System.Globalization;
using RushOrder.Desktop.Core.Payments;

namespace RushOrder.Desktop.Core.Printing;

public sealed record KitchenLine(int Quantity, string Name, IReadOnlyList<string> Options, string? Notes);

/// <param name="Number">Null for an order taken without the network, which has none yet.</param>
/// <param name="Station">Null when it carries the whole order.</param>
public sealed record KitchenSlip(
    string TableName, string? Number, string? Station, DateTimeOffset At, IReadOnlyList<KitchenLine> Lines, string? Notes);

/// <summary>What comes out of the printer.</summary>
public static class Tickets
{
    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");

    public static byte[] Kitchen(KitchenSlip slip, int columns)
    {
        var paper = new EscPosBuilder(columns)
            .Align(TextAlign.Center)
            .Bold(true).Size(TextSize.Big).Line(slip.TableName)
            .Size(TextSize.Normal);
        if (slip.Station is { } station) paper.Line(station);
        paper.Bold(false)
            .Line($"{slip.Number ?? "Sin número"} - {slip.At.ToString("HH:mm", Spanish)}")
            .Align(TextAlign.Left)
            .Rule();
        foreach (var line in slip.Lines)
        {
            paper.Bold(true).Size(TextSize.Tall).Line($"{line.Quantity} x {line.Name}", indent: 4).Size(TextSize.Normal).Bold(false);
            foreach (var option in line.Options) paper.Line(option, start: 4, indent: 4);
            if (!string.IsNullOrWhiteSpace(line.Notes)) paper.Bold(true).Line($"* {line.Notes}", start: 4, indent: 6).Bold(false);
        }
        paper.Rule();
        if (!string.IsNullOrWhiteSpace(slip.Notes)) paper.Bold(true).Line($"Nota: {slip.Notes}").Bold(false);
        return paper.Cut().ToArray();
    }

    /// <summary>The simplified invoice. The VAT is already in the prices and the tip is outside it.</summary>
    /// <param name="isCopy">It was printed before: the number is the same and the paper says so.</param>
    public static byte[] Receipt(TicketDto ticket, int columns, bool isCopy)
    {
        var issuer = ticket.Ticket;
        var paper = new EscPosBuilder(columns)
            .Align(TextAlign.Center)
            .Bold(true).Size(TextSize.Tall).Line(ticket.RestaurantName).Size(TextSize.Normal).Bold(false)
            .Line(issuer.LegalName)
            .Line($"NIF: {issuer.TaxId}")
            .Line(issuer.FiscalAddress);
        if (!string.IsNullOrWhiteSpace(ticket.RestaurantPhone)) paper.Line($"Tel. {ticket.RestaurantPhone}");
        paper.Feed().Bold(true).Line("FACTURA SIMPLIFICADA");
        if (isCopy) paper.Line("COPIA");
        paper.Bold(false)
            .Align(TextAlign.Left)
            .Pair("Número", issuer.Number)
            .Pair("Fecha", ticket.PaidAt.ToString("dd/MM/yyyy HH:mm", Spanish));
        if (issuer.TableName.Length > 0) paper.Pair("Mesa", issuer.TableName);
        paper.Rule();

        foreach (var item in ticket.Items) paper.Pair($"{item.Quantity} {item.Name}", Amount(item.LineTotal), indent: 2);
        if (ticket.DiscountAmount > 0) paper.Pair("Descuento", $"-{Amount(ticket.DiscountAmount)}");
        paper.Rule()
            .Pair("Base imponible", Amount(ticket.TaxableBase))
            .Pair($"IVA {(ticket.TaxRate * 100).ToString("0.##", Spanish)}%", Amount(ticket.TaxAmount));
        if (ticket.TipAmount > 0) paper.Pair("Propina (sin IVA)", Amount(ticket.TipAmount));
        return paper
            .Bold(true).Size(TextSize.Tall).Pair("TOTAL", $"{Amount(ticket.Total)} {Symbol(ticket.Currency)}")
            .Size(TextSize.Normal).Bold(false)
            .Pair("Forma de pago", issuer.Method)
            .Line("IVA incluido en los precios")
            .Feed()
            .Align(TextAlign.Center).Line("Gracias por su visita")
            .Cut().ToArray();
    }

    public static byte[] Test(string terminalName, DateTimeOffset at, int columns) =>
        new EscPosBuilder(columns)
            .Align(TextAlign.Center)
            .Bold(true).Size(TextSize.Big).Line("Rush Order").Size(TextSize.Normal).Bold(false)
            .Line("Prueba de impresión")
            .Line($"{terminalName} - {at.ToString("dd/MM/yyyy HH:mm", Spanish)}")
            .Align(TextAlign.Left)
            .Rule()
            .Line("áéíóú ñ ç ü ¿? ¡! àèò €")
            .Pair("Izquierda", "Derecha")
            .Rule()
            .Cut().ToArray();

    private static string Amount(decimal value) => value.ToString("N2", Spanish);

    private static string Symbol(string currency) => currency == "EUR" ? "€" : currency;
}
