using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;

namespace RushOrder.Desktop.Avalonia.Attention;

public interface IWindowAttention
{
    /// <summary>Asks the desktop to point at the app, unless its window is already the active one.</summary>
    void Request();
}

/// <summary>Flashes the main window's taskbar button until someone brings it to the front: with
/// FlashWindowEx on Windows, and on Linux by marking the window as demanding attention, which most
/// window managers show on the taskbar and clear when it is activated. Avalonia has neither.</summary>
public sealed class WindowAttention : IWindowAttention
{
    private readonly ILogger<WindowAttention> _logger;
    private readonly Action<IntPtr> _flash;
    private Window? _window;

    public WindowAttention(ILogger<WindowAttention> logger) : this(logger, FlashNative) { }

    internal WindowAttention(ILogger<WindowAttention> logger, Action<IntPtr> flash)
    {
        _logger = logger;
        _flash = flash;
    }

    public void Attach(Window window) => _window = window;

    // Orders arrive on hub threads.
    public void Request() => Dispatcher.UIThread.Post(Flash);

    private void Flash()
    {
        if (_window is not { IsActive: false } window) return;
        if (window.TryGetPlatformHandle()?.Handle is not { } handle) return;
        try
        {
            _flash(handle);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or ExternalException)
        {
            // A desktop without a taskbar, or a library missing: the beep is still there.
            _logger.LogInformation(ex, "Could not flash the taskbar");
        }
    }

    private static void FlashNative(IntPtr handle)
    {
        if (handle == IntPtr.Zero) return;
        if (OperatingSystem.IsWindows()) FlashWindows(handle);
        else if (OperatingSystem.IsLinux()) DemandAttentionX11(handle);
    }

    // ── Windows ──────────────────────────────────────────────────────────────

    private const uint FlashTray = 0x2;
    private const uint FlashUntilForeground = 0xC;

    [StructLayout(LayoutKind.Sequential)]
    private struct FlashInfo
    {
        public uint Size;
        public IntPtr Window;
        public uint Flags;
        public uint Count;
        public uint Timeout;
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FlashWindowEx(ref FlashInfo info);

    private static void FlashWindows(IntPtr handle)
    {
        var info = new FlashInfo
        {
            Size = (uint)Marshal.SizeOf<FlashInfo>(),
            Window = handle,
            Flags = FlashTray | FlashUntilForeground,
        };
        FlashWindowEx(ref info);
    }

    // ── Linux (X11) ──────────────────────────────────────────────────────────

    private const string X11 = "libX11.so.6";
    private const int ClientMessage = 33;
    private const long SubstructureMask = (1L << 19) | (1L << 20);
    private const long NetWmStateAdd = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct XClientMessageEvent
    {
        public int Type;
        public IntPtr Serial;
        public int SendEvent;
        public IntPtr Display;
        public IntPtr Window;
        public IntPtr MessageType;
        public int Format;
        public IntPtr Data0, Data1, Data2, Data3, Data4;
    }

    // XEvent is a union of 24 longs; the message must be sent in a buffer that size.
    [StructLayout(LayoutKind.Explicit, Size = 24 * 8)]
    private struct XEvent
    {
        [FieldOffset(0)] public XClientMessageEvent Client;
    }

    [DllImport(X11)] private static extern IntPtr XOpenDisplay(IntPtr name);
    [DllImport(X11)] private static extern int XCloseDisplay(IntPtr display);
    [DllImport(X11)] private static extern IntPtr XDefaultRootWindow(IntPtr display);
    [DllImport(X11)] private static extern int XFlush(IntPtr display);

    [DllImport(X11)]
    private static extern IntPtr XInternAtom(IntPtr display, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, int onlyIfExists);

    [DllImport(X11)]
    private static extern int XSendEvent(IntPtr display, IntPtr window, int propagate, IntPtr mask, ref XEvent e);

    // The EWMH way: ask the window manager, through the root window, to add the state. A
    // connection of our own does it, since Avalonia does not share its display.
    private static void DemandAttentionX11(IntPtr window)
    {
        var display = XOpenDisplay(IntPtr.Zero);
        if (display == IntPtr.Zero) return;
        try
        {
            var e = new XEvent
            {
                Client = new XClientMessageEvent
                {
                    Type = ClientMessage,
                    SendEvent = 1,
                    Display = display,
                    Window = window,
                    MessageType = XInternAtom(display, "_NET_WM_STATE", 0),
                    Format = 32,
                    Data0 = (IntPtr)NetWmStateAdd,
                    Data1 = XInternAtom(display, "_NET_WM_STATE_DEMANDS_ATTENTION", 0),
                    Data3 = 1,
                },
            };
            XSendEvent(display, XDefaultRootWindow(display), 0, (IntPtr)SubstructureMask, ref e);
            XFlush(display);
        }
        finally
        {
            XCloseDisplay(display);
        }
    }
}
