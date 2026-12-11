namespace RushOrder.Desktop.Core.Printing;

public enum PrinterKind
{
    None,
    /// <summary>One installed on this machine: Windows' own, or CUPS on Linux.</summary>
    System,
    /// <summary>One on the network that takes raw bytes on a TCP port.</summary>
    Network,
}

/// <param name="Name">Of the installed printer.</param>
/// <param name="Host">Of the network printer, name or address.</param>
/// <param name="Columns">Characters per line: 32 on 58 mm paper, 48 on 80 mm.</param>
public sealed record PrinterConfig(
    PrinterKind Kind = PrinterKind.None, string? Name = null, string? Host = null, int Port = PrinterConfig.RawPort,
    int Columns = PrinterConfig.WidePaper)
{
    public const int RawPort = 9100;
    public const int NarrowPaper = 32;
    public const int WidePaper = 48;

    /// <summary>Whether there is enough to print with.</summary>
    public bool IsReady() => Kind switch
    {
        PrinterKind.System => !string.IsNullOrWhiteSpace(Name),
        PrinterKind.Network => !string.IsNullOrWhiteSpace(Host) && Port is > 0 and <= 65535,
        _ => false,
    };
}

/// <param name="StationId">The station whose dishes it prints; null for whole orders.</param>
public sealed record KitchenPrinter(Guid? StationId, PrinterConfig Printer);
