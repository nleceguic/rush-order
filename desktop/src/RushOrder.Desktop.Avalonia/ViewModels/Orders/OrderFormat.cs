using System.Globalization;
using RushOrder.Desktop.Avalonia.Controls;
using RushOrder.Desktop.Avalonia.ViewModels.Home;
using RushOrder.Desktop.Core.Orders;
using RushOrder.Desktop.Core.Results;

namespace RushOrder.Desktop.Avalonia.ViewModels.Orders;

/// <summary>How the orders screen writes amounts, times, states and refusals.</summary>
public static class OrderFormat
{
    private static CultureInfo Spanish => AppCulture.Spanish;

    public static string Money(decimal amount) => HomeFormat.Money(amount);

    /// <summary>"10 %" for 0.10.</summary>
    public static string Rate(decimal rate) => (rate * 100).ToString("0.##", Spanish) + " %";

    public static string Source(string source) => source == "QR" ? "QR" : "Sala";

    public static string Quantity(int quantity) => $"{quantity}×";

    /// <summary>What sets a line apart: the options picked and the note for the kitchen.</summary>
    public static string LineDetail(IEnumerable<string> modifiers, string? notes) =>
        string.Join(" · ", modifiers.Append(notes).Where(t => !string.IsNullOrWhiteSpace(t)));

    /// <summary>"hace 4 min", or "ahora" within the first minute.</summary>
    public static string Ago(TimeSpan span) => span.TotalMinutes < 1 ? "ahora" : $"hace {HomeFormat.Minutes(span)}";

    public static string StepLabel(OrderStatus status) => status switch
    {
        OrderStatus.Pending => "Recibido",
        OrderStatus.Confirmed => "Confirmado",
        OrderStatus.Preparing => "En cocina",
        OrderStatus.Ready => "Listo",
        OrderStatus.Served => "Servido",
        OrderStatus.Paid => "Cobrado",
        _ => "Cancelado",
    };

    public static StatusKind Kind(OrderStatus status) => status switch
    {
        OrderStatus.Pending or OrderStatus.Confirmed => StatusKind.New,
        OrderStatus.Preparing => StatusKind.Cooking,
        OrderStatus.Ready => StatusKind.Ready,
        OrderStatus.Cancelled => StatusKind.Late,
        _ => StatusKind.Served,
    };

    public static string StateLabel(OrderStatus status) => status switch
    {
        OrderStatus.Paid => "Cobrado",
        OrderStatus.Cancelled => "Cancelado",
        _ => StatusBadge.LabelFor(Kind(status)),
    };

    /// <summary>Reads an amount typed by hand, with comma or point; null when it is not one.</summary>
    public static decimal? ParseAmount(string? text)
    {
        var plain = text?.Replace("€", "").Trim().Replace('.', ',');
        return decimal.TryParse(plain, NumberStyles.AllowDecimalPoint, Spanish, out var amount)
               && decimal.Round(amount, 2) == amount
            ? amount
            : null;
    }

    /// <summary>Why a change was refused, in the words of the person at the till.</summary>
    public static string Explain(ApiError error) => error.Code switch
    {
        "order.invalid_transition" => "Alguien ya ha cambiado este pedido.",
        "order.not_editable" => "El pedido ya está en cocina o cerrado y no se puede cambiar.",
        "order.last_item" => "Es el último plato del pedido. Si sobra, cancela el pedido.",
        "order.out_of_stock" => "No queda bastante de uno de los platos.",
        "order.has_payments" => "La cuenta ya tiene pagos: este pedido no se puede quitar ni cancelar.",
        "table_not_free" => "La mesa ya no está libre. Revisa la mesa elegida.",
        "bill.empty" => "A esta mesa no le queda nada por pagar.",
        "bill.busy" => "Un cliente está pagando desde el móvil. Espera a que termine.",
        "bill.mode_locked" => "La mesa ya está dividiendo la cuenta de otra forma.",
        "bill.parts_locked" => "La mesa ya está dividiendo la cuenta entre otro número de personas.",
        "bill.shares_taken" => "Todas las partes están pagadas o pagándose.",
        "bill.items_unavailable" => "Alguno de esos platos ya está pagado o pagándose.",
        "bill.amount_changed" => "La cuenta ha cambiado. Revisa el importe.",
        _ when error.Kind == ApiErrorKind.Forbidden => "Tu usuario no puede hacer este cambio.",
        _ when error.StatusCode is 400 or 422 => "El servidor no ha aceptado el cambio.",
        _ => WidgetMessages.For(error),
    };

    /// <summary>What a change to an order is about: "Mesa 4 · #2026-0851".</summary>
    public static string ChangeLabel(string tableName, string orderNumber) =>
        orderNumber.Length > 0 ? $"{tableName} · {orderNumber}" : tableName;

    /// <summary>Whether a failed request may still have gone through.</summary>
    public static bool IsUncertain(ApiError error) =>
        error.Kind is ApiErrorKind.Offline or ApiErrorKind.InvalidResponse || error.StatusCode >= 500;
}
