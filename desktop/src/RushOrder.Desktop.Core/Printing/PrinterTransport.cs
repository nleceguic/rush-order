using System.ComponentModel;
using System.Diagnostics;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace RushOrder.Desktop.Core.Printing;

/// <summary>The way to the printers. Sending throws when the printer cannot be reached.</summary>
public interface IPrinterTransport
{
    Task SendAsync(PrinterConfig printer, byte[] data, CancellationToken ct);

    /// <summary>The printers installed on this machine.</summary>
    Task<IReadOnlyList<string>> ListAsync(CancellationToken ct);
}

public sealed class PrinterTransport : IPrinterTransport
{
    public Task SendAsync(PrinterConfig printer, byte[] data, CancellationToken ct) => printer.Kind switch
    {
        PrinterKind.Network => SendToNetworkAsync(printer.Host!, printer.Port, data, ct),
        PrinterKind.System when OperatingSystem.IsWindows() => Task.Run(() => WindowsSpooler.Send(printer.Name!, data), ct),
        PrinterKind.System => Cups.SendAsync(printer.Name!, data, ct),
        _ => throw new InvalidOperationException("There is no printer to send to."),
    };

    public Task<IReadOnlyList<string>> ListAsync(CancellationToken ct) =>
        OperatingSystem.IsWindows() ? Task.Run(WindowsSpooler.List, ct) : Cups.ListAsync(ct);

    private static async Task SendToNetworkAsync(string host, int port, byte[] data, CancellationToken ct)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(host, port, ct);
        await client.GetStream().WriteAsync(data, ct);
        // Says the job is over, so nothing is lost by closing while the printer still reads.
        client.Client.Shutdown(SocketShutdown.Send);
    }
}

/// <summary>CUPS through its command line tools.</summary>
internal static class Cups
{
    public static async Task SendAsync(string printer, byte[] data, CancellationToken ct)
    {
        using var process = Start("lp", ["-d", printer, "-o", "raw", "-s"], redirectInput: true);
        await process.StandardInput.BaseStream.WriteAsync(data, ct);
        process.StandardInput.Close();
        var error = await process.StandardError.ReadToEndAsync(ct);
        await process.WaitForExitAsync(ct);
        if (process.ExitCode != 0) throw new IOException($"lp failed: {error.Trim()}");
    }

    public static async Task<IReadOnlyList<string>> ListAsync(CancellationToken ct)
    {
        using var process = Start("lpstat", ["-e"], redirectInput: false);
        var output = await process.StandardOutput.ReadToEndAsync(ct);
        await process.WaitForExitAsync(ct);
        return output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private static Process Start(string command, IEnumerable<string> arguments, bool redirectInput) =>
        Process.Start(new ProcessStartInfo(command, arguments)
        {
            RedirectStandardInput = redirectInput,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        }) ?? throw new IOException($"{command} could not be started.");
}

/// <summary>The Windows spooler, which hands the bytes to the printer as they are.</summary>
[SupportedOSPlatform("windows")]
internal static class WindowsSpooler
{
    private const int LocalPrinters = 0x2;
    private const int ConnectedPrinters = 0x4;

    public static void Send(string printer, byte[] data)
    {
        Check(OpenPrinter(printer, out var handle, IntPtr.Zero));
        try
        {
            var document = new DocInfo { Name = "Rush Order", DataType = "RAW" };
            Check(StartDocPrinter(handle, 1, ref document) != 0);
            Check(StartPagePrinter(handle));
            Check(WritePrinter(handle, data, data.Length, out var written) && written == data.Length);
            Check(EndPagePrinter(handle));
            Check(EndDocPrinter(handle));
        }
        finally
        {
            // Also abandons a document that was not finished.
            ClosePrinter(handle);
        }
    }

    public static IReadOnlyList<string> List()
    {
        const int level = 4;
        EnumPrinters(LocalPrinters | ConnectedPrinters, null, level, IntPtr.Zero, 0, out var size, out _);
        if (size == 0) return [];
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            Check(EnumPrinters(LocalPrinters | ConnectedPrinters, null, level, buffer, size, out _, out var count));
            var each = Marshal.SizeOf<PrinterInfo4>();
            return [.. Enumerable.Range(0, count).Select(i => Marshal.PtrToStructure<PrinterInfo4>(buffer + i * each).Name).Order()];
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static void Check(bool succeeded)
    {
        if (!succeeded) throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DocInfo
    {
        [MarshalAs(UnmanagedType.LPWStr)] public string Name;
        [MarshalAs(UnmanagedType.LPWStr)] public string? OutputFile;
        [MarshalAs(UnmanagedType.LPWStr)] public string DataType;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PrinterInfo4
    {
        [MarshalAs(UnmanagedType.LPWStr)] public string Name;
        [MarshalAs(UnmanagedType.LPWStr)] public string? Server;
        public int Attributes;
    }

    [DllImport("winspool.drv", EntryPoint = "OpenPrinterW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool OpenPrinter(string name, out IntPtr handle, IntPtr defaults);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool ClosePrinter(IntPtr handle);

    [DllImport("winspool.drv", EntryPoint = "StartDocPrinterW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int StartDocPrinter(IntPtr handle, int level, ref DocInfo document);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool EndDocPrinter(IntPtr handle);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool StartPagePrinter(IntPtr handle);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool EndPagePrinter(IntPtr handle);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool WritePrinter(IntPtr handle, byte[] data, int count, out int written);

    [DllImport("winspool.drv", EntryPoint = "EnumPrintersW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool EnumPrinters(
        int flags, string? name, int level, IntPtr buffer, int size, out int needed, out int returned);
}
