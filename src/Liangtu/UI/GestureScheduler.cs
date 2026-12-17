namespace Liangtu;
// Gesture deadlines must run while the overlay is hidden, independently of rendering.
public sealed class GestureScheduler : IDisposable
{
    readonly Gesture policy = new();
    readonly DispatcherTimer timer;
    readonly Func<double> now;
    readonly Action<GestureAction> dispatch;
    public GestureScheduler(Action<GestureAction> dispatch, Func<double>? now = null)
    {
        this.dispatch = dispatch;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        this.now = now ?? (() => clock.Elapsed.TotalSeconds);
        timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(12) };
        timer.Tick += (_, _) => {
            var action = policy.Tick(this.now());
            if (action == GestureAction.None) return;
            // Tick consumes the hold but leaves the press pending until release.
            // Stop before dispatch, which may enter a nested dispatcher loop.
            Cancel();
            dispatch(action);
        };
    }
    public GestureAction Down(double time, int clicks = 1)
    {
        var a = policy.Down(time, clicks);
        timer.IsEnabled = policy.HasPending;
        return a;
    }
    public GestureAction Move(double distance)
    {
        var action = policy.Move(distance);
        if (action == GestureAction.Drag) Cancel();
        return action;
    }
    public GestureAction Up(double time, double interval)
    {
        var a = policy.Up(time, interval);
        timer.IsEnabled = policy.HasPending;
        return a;
    }
    public void Cancel()
    {
        policy.Cancel();
        timer.Stop();
    }
    public void Dispose() => Cancel();
}
