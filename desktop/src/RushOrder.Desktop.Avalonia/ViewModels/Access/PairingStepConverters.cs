using Avalonia.Data.Converters;

namespace RushOrder.Desktop.Avalonia.ViewModels.Access;

public static class PairingStepConverters
{
    public static readonly IValueConverter IsCredentials =
        new FuncValueConverter<PairingStep, bool>(s => s == PairingStep.Credentials);

    public static readonly IValueConverter IsTerminal =
        new FuncValueConverter<PairingStep, bool>(s => s == PairingStep.Terminal);
}
