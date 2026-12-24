using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Microsoft.Extensions.Logging.Abstractions;
using RushOrder.Desktop.Avalonia.Attention;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.Attention;

public class WindowAttentionTests
{
    // The headless platform never takes activation away from a window, so the inactive window
    // here is one not shown yet.
    [AvaloniaFact]
    public void The_taskbar_flashes_only_while_the_window_is_not_the_active_one()
    {
        var flashed = new List<IntPtr>();
        var attention = new WindowAttention(NullLogger<WindowAttention>.Instance, flashed.Add);
        var window = new Window();
        attention.Attach(window);

        attention.Request();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal([window.TryGetPlatformHandle()!.Handle], flashed);

        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.True(window.IsActive);
        attention.Request();
        Dispatcher.UIThread.RunJobs();
        Assert.Single(flashed);
    }

    [AvaloniaFact]
    public void Without_a_window_nothing_happens()
    {
        var flashed = new List<IntPtr>();
        new WindowAttention(NullLogger<WindowAttention>.Instance, flashed.Add).Request();
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(flashed);
    }
}
