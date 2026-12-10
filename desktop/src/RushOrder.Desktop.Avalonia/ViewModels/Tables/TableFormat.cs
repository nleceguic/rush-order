using System.Globalization;
using RushOrder.Desktop.Avalonia.Controls;

namespace RushOrder.Desktop.Avalonia.ViewModels.Tables;

/// <summary>How the tables screen writes states, times and names.</summary>
public static class TableFormat
{
    private static CultureInfo Spanish => AppCulture.Spanish;

    /// <summary>The five states of the floor plan, in the legend's order.</summary>
    public static readonly IReadOnlyList<StatusKind> States =
        [StatusKind.Free, StatusKind.Occupied, StatusKind.BillRequested, StatusKind.Booked, StatusKind.Cleaning];

    public static StatusKind Kind(string status, bool billRequested) => status switch
    {
        "Occupied" when billRequested => StatusKind.BillRequested,
        "Occupied" => StatusKind.Occupied,
        "Reserved" => StatusKind.Booked,
        "Cleaning" => StatusKind.Cleaning,
        _ => StatusKind.Free,
    };

    /// <summary>The state as the floor plan names it; the badge's generic "Limpieza" reads as a
    /// task here.</summary>
    public static string Label(StatusKind kind) =>
        kind == StatusKind.Cleaning ? "Por limpiar" : StatusBadge.LabelFor(kind);

    /// <summary>"7" for "Mesa 7"; other names, such as "Barra 2", stay whole.</summary>
    public static string Number(string name) =>
        name.StartsWith("Mesa ", StringComparison.OrdinalIgnoreCase) ? name[5..].Trim() : name;

    /// <summary>"38 min"; from an hour on "1 h 04", as short as the table can hold.</summary>
    public static string Seated(TimeSpan span)
    {
        var minutes = Math.Max(0, (int)span.TotalMinutes);
        return minutes < 60 ? $"{minutes} min" : $"{minutes / 60} h {minutes % 60:00}";
    }

    public static string Clock(DateTimeOffset when) => when.ToString("HH:mm", Spanish);

    public static string Pax(int capacity) => $"{capacity} pax";

    public static string Guests(int count) => count == 1 ? "1 comensal" : $"{count} comensales";

    /// <summary>"Miguel L." for "Miguel López".</summary>
    public static string ShortName(string fullName)
    {
        var parts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length < 2 ? fullName.Trim() : $"{parts[0]} {char.ToUpper(parts[1][0], Spanish)}.";
    }

    public static string Money(decimal amount) => amount.ToString("C2", Spanish);

    /// <summary>Sorts "Mesa 2" before "Mesa 10".</summary>
    public static int CompareNames(string a, string b) =>
        string.Compare(a, b, Spanish, CompareOptions.NumericOrdering | CompareOptions.IgnoreCase);
}
