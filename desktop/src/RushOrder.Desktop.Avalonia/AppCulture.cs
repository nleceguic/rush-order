using System.Globalization;

namespace RushOrder.Desktop.Avalonia;

/// <summary>The interface is only in Spanish, so amounts, dates and times follow Spanish
/// conventions whatever the regional settings of the machine: a terminal set to English or a
/// Linux box without a locale would otherwise show "1,847.30".</summary>
internal static class AppCulture
{
    public static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");

    public static void Apply()
    {
        CultureInfo.DefaultThreadCurrentCulture = Spanish;
        CultureInfo.DefaultThreadCurrentUICulture = Spanish;
        CultureInfo.CurrentCulture = Spanish;
        CultureInfo.CurrentUICulture = Spanish;
    }
}
