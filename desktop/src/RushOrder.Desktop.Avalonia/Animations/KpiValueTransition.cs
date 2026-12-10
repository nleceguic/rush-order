using Avalonia.Threading;

namespace RushOrder.Desktop.Avalonia.Animations;

/// <summary>Standard (non-Composition) UI-thread value interpolator for KPI counters.
/// The animated value is a number rendered as text, which the Composition API cannot
/// animate (it only drives visual properties such as offset, scale or opacity). Drives <paramref name="onTick"/> via the Avalonia UI-thread animation clock at
/// roughly 60 steps over <paramref name="duration"/>, using an ease-out curve so the
/// counter settles rather than ticking linearly.</summary>
public static class KpiValueTransition
{
    public static IDisposable Animate(double from, double to, TimeSpan duration, Action<double> onTick)
    {
        var start = DateTime.UtcNow;
        // Avalonia 12 binds a timer to the dispatcher of the thread that creates it; the values
        // drive bound properties, so the timer must tick on the UI thread whoever calls this.
        DispatcherTimer? timer = null;
        timer = new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Render, Dispatcher.UIThread, (_, _) =>
        {
            var elapsed = DateTime.UtcNow - start;
            var t = Math.Clamp(elapsed.TotalMilliseconds / duration.TotalMilliseconds, 0, 1);
            var eased = 1 - Math.Pow(1 - t, 3);
            onTick(from + (to - from) * eased);
            if (t >= 1) timer!.Stop();
        });

        return new StopOnDispose(timer);
    }

    private sealed class StopOnDispose(DispatcherTimer timer) : IDisposable
    {
        public void Dispose() => timer.Stop();
    }
}
