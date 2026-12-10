using RushOrder.Desktop.Core.Results;

namespace RushOrder.Desktop.Avalonia.ViewModels;

public static class WidgetMessages
{
    public const string Loading = "Cargando…";
    public const string Empty = "Sin datos";
    public const string OfflineTitle = "Sin conexión";
    public const string ErrorTitle = "No disponible";
    public const string NoSalesYesterday = "Ayer no hubo ventas para comparar";

    public static string VersusYesterday(decimal changePercent) =>
        $"{(changePercent >= 0 ? "▲" : "▼")} {Math.Abs(changePercent):F1}% vs. ayer";

    public static string For(ApiError error) => error.Kind switch
    {
        ApiErrorKind.Offline => "No se puede contactar con el servidor.",
        ApiErrorKind.Unauthorized => "La sesión no es válida. Inicia sesión de nuevo.",
        ApiErrorKind.Forbidden => "Tu usuario no tiene acceso a estos datos.",
        ApiErrorKind.NotFound => "El servidor no encuentra estos datos.",
        ApiErrorKind.InvalidResponse => "El servidor ha enviado una respuesta que no se puede leer.",
        _ => "El servidor ha devuelto un error.",
    };
}
