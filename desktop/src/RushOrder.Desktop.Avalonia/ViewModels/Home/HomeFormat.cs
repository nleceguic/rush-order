using System.Globalization;
using RushOrder.Desktop.Core.Analytics;

namespace RushOrder.Desktop.Avalonia.ViewModels.Home;

/// <summary>How the home screen writes figures, in the Spanish the whole app uses.</summary>
public static class HomeFormat
{
    // A true minus sign: the hyphen reads as a dash next to a figure.
    private const string Minus = "−";

    private static CultureInfo Spanish => AppCulture.Spanish;

    public static string Money(decimal amount) => amount.ToString("C2", Spanish);

    public static string SignedMoney(decimal amount) => (amount < 0 ? Minus : "+") + Money(Math.Abs(amount));

    public static string SignedPercent(decimal percent)
    {
        var rounded = Math.Round(percent, MidpointRounding.AwayFromZero);
        return (rounded < 0 ? Minus : "+") + Math.Abs(rounded).ToString("0", Spanish) + " %";
    }

    public static string Percent(decimal percent) =>
        Math.Round(percent, MidpointRounding.AwayFromZero).ToString("0", Spanish) + " %";

    /// <summary>"Domingo, 6 de diciembre".</summary>
    public static string LongDate(DateTimeOffset when)
    {
        var text = when.ToString("dddd, d 'de' MMMM", Spanish);
        return char.ToUpper(text[0], Spanish) + text[1..];
    }

    public static string Clock(DateTimeOffset when) => when.ToString("HH:mm", Spanish);

    public static string DayName(DayOfWeek day) => Spanish.DateTimeFormat.GetDayName(day);

    /// <summary>"21 min"; from an hour on, "1 h 05 min", so a long wait reads at a glance.</summary>
    public static string Minutes(TimeSpan span)
    {
        var minutes = Math.Max(0, (int)span.TotalMinutes);
        return minutes < 60 ? $"{minutes} min" : $"{minutes / 60} h {minutes % 60:00} min";
    }

    /// <summary>How long ago, as the right-hand column of a list shows it.</summary>
    public static string Age(TimeSpan span) => span.TotalMinutes switch
    {
        < 1 => "ahora",
        < 60 => $"{(int)span.TotalMinutes} min",
        _ => $"{(int)span.TotalHours} h",
    };

    /// <summary>"Croquetas ×2, Gazpacho".</summary>
    public static string Dishes(IEnumerable<ActiveOrderItem> items) =>
        string.Join(", ", items.Select(i => i.Quantity > 1 ? $"{i.Name} ×{i.Quantity}" : i.Name));

    public static string Service(string? service) => service switch
    {
        "Lunch" => "Turno de comida",
        "Dinner" => "Turno de cena",
        "Closed" => "Fuera de servicio",
        _ => "",
    };

    /// <summary>Lower case and without accents, so "croqueta" finds "Croquetas" and "pure" finds "Puré".</summary>
    public static string Fold(string text)
    {
        var decomposed = text.ToLower(Spanish).Normalize(System.Text.NormalizationForm.FormD);
        return new string(decomposed.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
    }
}
