using System.Globalization;

namespace RushOrder.Infrastructure.Services;

/// <summary>How amounts and rates read on a Spanish receipt, whatever the server's own culture.</summary>
internal static class ReceiptText
{
    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");

    // 1234.5 EUR → "1.234,50 €"; another currency keeps its code after the amount.
    public static string Money(decimal amount, string currency)
        => amount.ToString("N2", Spanish) + " " + (currency == "EUR" ? "€" : currency);

    // 0.10 → "10 %", 0.055 → "5,5 %": Spanish style, with a non-breaking space before the sign.
    public static string VatRate(decimal rate)
        => (rate * 100).ToString("0.##", Spanish) + " %";
}
