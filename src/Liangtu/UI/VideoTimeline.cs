using System.Globalization;
using System.Windows.Controls.Primitives;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Automation;
namespace Liangtu;

public sealed class VideoTimeline : Canvas
{
    readonly Border hoverLine = new() { Width = 3, Height = 54, Background = Brushes.White, BorderBrush = Brushes.Black,
        BorderThickness = new Thickness(1,0,1,0), IsHitTestVisible = false, Visibility = Visibility.Hidden };
    readonly TextBlock hoverText = new() { Foreground = Theme.Token("OnAccent"), FontSize = 12, FontWeight = FontWeights.SemiBold };
    readonly Border bubble = new() { Background = Theme.Accent, CornerRadius = new CornerRadius(6), Padding = new Thickness(8,3,8,3),
        IsHitTestVisible = false, Visibility = Visibility.Hidden };
    readonly TimelineThumb left, right, cursor;
    IReadOnlyList<BitmapSource> frames = Array.Empty<BitmapSource>();
    VideoRange range = new(0);
    double position;
    DrawingGroup? background;
    readonly Brush muted = Theme.Muted, surface = Theme.ControlSurface, shade = new SolidColorBrush(Color.FromArgb(115, 20, 22, 27));
    readonly Pen outline = new(Theme.Outline, 1), accent = new(Theme.Accent, 2);
    readonly Typeface typeface = new(Theme.Font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    public bool Selection { get; }
    public VideoRange Range => range;
    public double Position => position;
    public event Action<double>? SeekRequested;
    public event Action<bool>? SelectionChanged;
    public event Action? ScrubStarted, ScrubCompleted;
    const double Inset = 18;
    double TrackWidth => Math.Max(1, ActualWidth - 2 * Inset);
    double X(double value) => Inset + (range.Duration > 0 ? value / range.Duration : 0) * TrackWidth;
    double Time(double x) => Math.Clamp((x - Inset) / TrackWidth, 0, 1) * range.Duration;
    public VideoTimeline(bool selection)
    {
        Selection = selection; Height = selection ? 102 : 32; Background = Brushes.Transparent; ClipToBounds = true;
        left = MakeThumb("裁剪起点", true, () => range.Start, value => SetStart(value));
        right = MakeThumb("裁剪终点", true, () => range.End, value => SetEnd(value));
        right.LayoutTransform = new ScaleTransform(-1,1);
        cursor = MakeThumb("播放位置", false, () => position, Seek);
        Children.Add(left); Children.Add(right); Children.Add(cursor);
        left.Visibility = right.Visibility = selection ? Visibility.Visible : Visibility.Collapsed;
        if (selection) {
            bubble.Child = hoverText;
            Children.Add(hoverLine); Children.Add(bubble);
            SetTop(hoverLine, 15); SetTop(bubble, 39);
            PreviewMouseMove += (_,e) => {
                var p = e.GetPosition(this);
                if (Mouse.Captured != null || range.Duration <= 0 || p.Y < 15 || p.Y > 69 || p.X < Inset || p.X > ActualWidth-Inset) {
                    HideHover(); return;
                }
                hoverText.Text = VideoRange.Format(Time(p.X));
                bubble.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
                var w = bubble.DesiredSize.Width;
                SetLeft(bubble, p.X+w+8 < ActualWidth ? p.X+8 : Math.Max(0,p.X-w-8));
                SetLeft(hoverLine,p.X - hoverLine.Width / 2);
                bubble.Visibility = hoverLine.Visibility = Visibility.Visible;
            };
            MouseLeave += (_,_) => HideHover();
            PreviewMouseDown += (_,_) => HideHover();
        }
        SizeChanged += (_, _) => { HideHover(); background = null; Refresh(); }; IsEnabled = false;
        MouseLeftButtonDown += (_, e) => { if (e.Handled || range.Duration <= 0) return; cursor.Focus(); Seek(Time(e.GetPosition(this).X)); e.Handled = true; };
    }
    void HideHover() => bubble.Visibility = hoverLine.Visibility = Visibility.Hidden;
    TimelineThumb MakeThumb(string name, bool handle, Func<double> get, Action<double> set)
    {
        var thumb = new TimelineThumb(get, set, () => range.Duration) {
            Width = 30, Height = Selection ? handle ? 58 : 70 : 28,
            Cursor = Cursors.SizeWE, Focusable = true, Foreground = Theme.Ink
        };
        VideoChrome.Hint(thumb, name + (Selection ? " · ← / → 微调 · Shift 加速" : " · ← / → 1 秒 · Shift 微调 0.1 秒"));
        thumb.SetResourceReference(Control.TemplateProperty, handle ? "TrimGrip" : Selection ? "FilmPlayhead" : "SeekDot");
        thumb.RenderTransform = new TranslateTransform();
        double grabOffset = 0;
        thumb.DragStarted += (_, _) => { thumb.Focus(); grabOffset = Mouse.GetPosition(this).X - X(get()); ScrubStarted?.Invoke(); set(get()); };
        // Mouse coordinates stay relative to the fixed track, even before WPF
        // has arranged the thumb at its new position.
        thumb.DragDelta += (_, _) => set(Time(Mouse.GetPosition(this).X - grabOffset));
        thumb.DragCompleted += (_, _) => ScrubCompleted?.Invoke();
        thumb.PreviewKeyDown += (_, e) => {
            var step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) == Selection ? 1 : .1;
            if (e.Key == Key.Left) set(get() - step); else if (e.Key == Key.Right) set(get() + step);
            else if (e.Key == Key.Home) set(0); else if (e.Key == Key.End) set(range.Duration); else return;
            e.Handled = true;
        };
        return thumb;
    }
    public void SetDuration(double duration) { range = new(duration); position = 0; background = null; IsEnabled = duration > 0; Refresh(); }
    public void SetFrames(IReadOnlyList<BitmapSource> images) { frames = images; background = null; InvalidateVisual(); }
    public void SetPosition(double value) { var next = Math.Clamp(double.IsFinite(value) ? value : 0, 0, range.Duration); if (Math.Abs(next - position) < .000001) return; position = next; Refresh(); }
    public void SetStart(double value) { range.SetStart(value); position = range.Start; Refresh(); SelectionChanged?.Invoke(true); }
    public void SetEnd(double value) { range.SetEnd(value); position = range.End; Refresh(); SelectionChanged?.Invoke(false); }
    public void ResetSelection() { range.Reset(); position = 0; Refresh(); SelectionChanged?.Invoke(true); }
    public void SetSelection(VideoSelection value)
    {
        var replacement = new VideoRange(range.Duration); replacement.SetEnd(value.End); replacement.SetStart(value.Start);
        range = replacement; position = range.Start; Refresh(); SelectionChanged?.Invoke(true);
    }
    void Seek(double value) { SetPosition(Selection ? range.ClampSelection(value) : value); SeekRequested?.Invoke(position); }
    void Refresh()
    {
        ((TranslateTransform)left.RenderTransform).X = X(range.Start) - Inset; SetTop(left, 13);
        ((TranslateTransform)right.RenderTransform).X = X(range.End) - (right.Width - Inset); SetTop(right, 13);
        ((TranslateTransform)cursor.RenderTransform).X = X(position) - cursor.Width / 2; SetTop(cursor, 2);
        // At a cut, leave the visible grips reachable under the playhead's transparent wings.
        if (Selection) cursor.HitBounds = new Rect(X(range.Start) - X(position) + cursor.Width / 2, 0, X(range.End) - X(range.Start), cursor.Height);
        InvalidateVisual();
    }
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (ActualWidth <= 2 * Inset) return;
        if (!Selection)
        {
            dc.DrawRoundedRectangle(outline.Brush, null, new Rect(Inset, 15, TrackWidth, 3), 1.5, 1.5);
            dc.DrawRoundedRectangle(accent.Brush, null, new Rect(Inset, 15, Math.Max(0, X(position) - Inset), 3), 1.5, 1.5); return;
        }
        if (background == null) { background = new DrawingGroup(); using (var cached = background.Open()) DrawBackground(cached); if (background.CanFreeze) background.Freeze(); }
        dc.DrawDrawing(background);
        dc.DrawRectangle(shade, null, new Rect(Inset, 16, Math.Max(0, X(range.Start) - Inset), 52));
        dc.DrawRectangle(shade, null, new Rect(X(range.End), 16, Math.Max(0, ActualWidth - Inset - X(range.End)), 52));
        dc.DrawRectangle(Theme.Accent, null, new Rect(X(range.Start), 13, X(range.End)-X(range.Start), 3));
        dc.DrawRectangle(Theme.Accent, null, new Rect(X(range.Start), 68, X(range.End)-X(range.Start), 3));
    }
    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi) { base.OnDpiChanged(oldDpi, newDpi); background = null; InvalidateVisual(); }
    void DrawBackground(DrawingContext dc)
    {
        var strip = new Rect(Inset, 16, TrackWidth, 52);
        dc.PushClip(new RectangleGeometry(strip, 4, 4));
        dc.DrawRectangle(surface, null, strip);
        if (frames.Count > 0)
        {
            var width = TrackWidth / frames.Count;
            for (var i = 0; i < frames.Count; i++)
            {
                var cell = new Rect(Inset + i * width, 16, width, 52); var frame = frames[i];
                var scale = Math.Max(width / frame.PixelWidth, 52.0 / frame.PixelHeight);
                dc.PushClip(new RectangleGeometry(cell)); dc.DrawImage(frame, new Rect(cell.X + (width - frame.PixelWidth * scale) / 2, cell.Y + (52 - frame.PixelHeight * scale) / 2, frame.PixelWidth * scale, frame.PixelHeight * scale)); dc.Pop();
            }
        }
        dc.Pop();
        dc.DrawRoundedRectangle(null, outline, strip, 4, 4);
        for (var i = 0; i <= 4; i++)
        {
            var x = Inset + TrackWidth * i / 4;
            dc.DrawLine(outline, new Point(x, 77), new Point(x, 82));
            var label = new FormattedText(VideoRange.Format(range.Duration * i / 4).Split('.')[0], CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 11, muted, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(label, new Point(Math.Clamp(x - label.Width / 2, 0, Math.Max(0, ActualWidth - label.Width)), 84));
        }
    }
}

internal sealed class TimelineThumb : Thumb
{
    internal readonly Func<double> Read, Limit;
    internal readonly Action<double> Write;
    public TimelineThumb(Func<double> read, Action<double> write, Func<double> limit) { Read = read; Write = write; Limit = limit; }
    internal Rect? HitBounds { get; set; }
    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        if (VisualChildrenCount == 0) return;
        // Keep the shared templates at their authored size inside the wider thumb.
        if (GetVisualChild(0) is Border grip) grip.Margin = new Thickness(2, 0, 12, 0);
        else if (GetVisualChild(0) is Grid head) head.Width = 18;
    }
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
    }
    protected override HitTestResult? HitTestCore(PointHitTestParameters hit) =>
        HitBounds is Rect bounds && !bounds.Contains(hit.HitPoint) ? null : base.HitTestCore(hit);
    protected override AutomationPeer OnCreateAutomationPeer() => new TimelineThumbPeer(this);
}
internal sealed class TimelineThumbPeer : FrameworkElementAutomationPeer, IRangeValueProvider
{
    TimelineThumb Thumb => (TimelineThumb)Owner;
    public TimelineThumbPeer(TimelineThumb owner) : base(owner) { }
    protected override string GetClassNameCore() => "VideoTimelineHandle";
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Slider;
    public override object? GetPattern(PatternInterface pattern) => pattern == PatternInterface.RangeValue ? this : base.GetPattern(pattern);
    public bool IsReadOnly => !Thumb.IsEnabled;
    public double LargeChange => 1;
    public double SmallChange => .1;
    public double Maximum => Thumb.Limit();
    public double Minimum => 0;
    public double Value => Thumb.Read();
    public void SetValue(double value) { if (!Thumb.IsEnabled) throw new ElementNotEnabledException(); Thumb.Write(value); }
}
