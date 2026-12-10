using Avalonia.Data.Converters;

namespace RushOrder.Desktop.Avalonia.ViewModels.Access;

public static class StaffListStateConverters
{
    public static readonly IValueConverter IsReady =
        new FuncValueConverter<StaffListState, bool>(s => s == StaffListState.Ready);

    public static readonly IValueConverter IsNotReady =
        new FuncValueConverter<StaffListState, bool>(s => s != StaffListState.Ready);

    public static readonly IValueConverter CanRetry =
        new FuncValueConverter<StaffListState, bool>(s => s is StaffListState.Error or StaffListState.Offline);

    public static readonly IValueConverter IsRevoked =
        new FuncValueConverter<StaffListState, bool>(s => s == StaffListState.TerminalRevoked);

    public static readonly IValueConverter Message = new FuncValueConverter<StaffListState, string>(s => s switch
    {
        StaffListState.Loading => "Cargando el personal…",
        StaffListState.Empty =>
            "Nadie del restaurante tiene un PIN configurado. Entra con email y contraseña para empezar el turno.",
        StaffListState.Offline => "No hay conexión con el servidor. Se cargará en cuanto vuelva.",
        StaffListState.TerminalRevoked =>
            "Este terminal ya no está emparejado. Un propietario o un encargado tiene que emparejarlo de nuevo.",
        StaffListState.Error => "No se ha podido cargar el personal.",
        _ => "",
    });
}
