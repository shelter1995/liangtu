using System.Windows.Controls.Primitives;

namespace Liangtu;

internal sealed class VideoAnnotationTrack : ScrollViewer
{
    readonly Canvas canvas = new() { Background = Brushes.Transparent, ClipToBounds = true };
    readonly Border cursor = new() { Width = 2, Background = Theme.Ink, IsHitTestVisible = false, RenderTransform = new TranslateTransform() };
    readonly System.Windows.Shapes.Rectangle slot = new() {
        Stroke = Theme.Muted, StrokeDashArray = new DoubleCollection { 4, 4 }, RadiusX = 8, RadiusY = 8,
        Opacity = .42, IsHitTestVisible = false
    };
    readonly TextBlock prompt = VideoChrome.Label("添加文字或图形后，在这里调整显示时长", 11);
    readonly Dictionary<Guid, (Grid row, Border face, TextBlock label, int lane)> rows = new();
    VideoAnnotation[] elements = Array.Empty<VideoAnnotation>();
    Guid? selected;
    bool dragging;
    double duration, position;
    const double Inset = 18, RowHeight = 32;
    double TrackWidth => Math.Max(1, ActualWidth - 2 * Inset);
    double X(double seconds) => Inset + seconds / Math.Max(.001, duration) * TrackWidth;
    public event Action<Guid>? Selected;
    public event Action<double>? SeekRequested;
    public event Action? EditStarted, EditCompleted;
    public event Action<Guid, VideoElementTime>? TimeChanging;
    public VideoAnnotationTrack()
    {
        Content = canvas; HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden; VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        Height = 72; VerticalContentAlignment = VerticalAlignment.Top; Visibility = Visibility.Visible; Focusable = false;
        // Keep the full timeline width even when a vertical scrollbar appears.
        // Its 18-DIP end inset already leaves room for the scrollbar.
        SizeChanged += (_, _) => { canvas.Width = Math.Max(1,ActualWidth); RefreshPositions(); };
        System.Windows.Automation.AutomationProperties.SetName(this, "标注显示时长轨道");
    }
    public void SetElements(IReadOnlyList<VideoAnnotation> value, double length, Guid? id)
    {
        elements = value.ToArray(); duration = length; selected = id;
        if (dragging) return;
        var lanes = new List<double>();
        var layout = new Dictionary<Guid, int>();
        foreach (var element in elements.OrderBy(x => x.Time.Start)) {
            int lane = lanes.FindIndex(end => end <= element.Time.Start);
            if (lane < 0) { lane = lanes.Count; lanes.Add(0); }
            lanes[lane] = element.Time.End;
            layout.Add(element.Id, lane);
        }
        if (canvas.Children.Count == 0 || layout.Count != rows.Count ||
            layout.Any(pair => !rows.TryGetValue(pair.Key, out var row) || row.lane != pair.Value))
            Rebuild(layout, lanes.Count);
        foreach (var element in elements) {
            var (row, face, label, _) = rows[element.Id];
            var active = element.Id == selected;
            face.Background = active ? Theme.Accent : Theme.Token("Hover");
            face.BorderBrush = active ? Theme.Accent : Theme.Outline;
            label.Foreground = active ? Theme.Token("OnAccent") : Theme.Ink;
            label.Text = element.Text?.Text.Replace('\n', ' ') is { Length: > 0 } text ? text : element.Name;
            row.ToolTip = element.Name + " · " + VideoRange.Format(element.Time.Start) + " — " + VideoRange.Format(element.Time.End);
        }
        RefreshPositions();
    }
    public void SetPosition(double value) { position = value; if (elements.Length > 0) ((TranslateTransform)cursor.RenderTransform).X = X(value) - 1; }
    void Rebuild(Dictionary<Guid, int> layout, int laneCount)
    {
        var hadFocus = IsKeyboardFocusWithin;
        canvas.Children.Clear(); rows.Clear();
        if (elements.Length == 0) {
            prompt.IsHitTestVisible = false;
            prompt.TextAlignment = TextAlignment.Center;
            canvas.Children.Add(slot); canvas.Children.Add(prompt);
        }
        foreach (var element in elements.OrderBy(x => x.Time.Start)) {
            int lane = layout[element.Id];
            var row = new Grid { Height = 26, RenderTransform = new TranslateTransform(), Focusable = true };
            var face = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12) };
            var label = new TextBlock { Margin = new Thickness(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 11, IsHitTestVisible = false };
            face.Child = label; row.Children.Add(face);
            foreach (var kind in new[] { "move", "start", "end" }) {
                var thumb = new Thumb { Cursor = Cursors.SizeWE, Background = Brushes.Transparent, Focusable = false };
                var border = new FrameworkElementFactory(typeof(Border)); border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
                if (kind != "move") {
                    thumb.Width = 24;
                    thumb.Margin = kind == "start" ? new Thickness(-14,0,0,0) : new Thickness(0,0,-14,0);
                    thumb.HorizontalAlignment = kind == "start" ? HorizontalAlignment.Left : HorizontalAlignment.Right;
                    var grip = new FrameworkElementFactory(typeof(Border));
                    grip.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Foreground") { Source = label });
                    grip.SetValue(MarginProperty, kind == "start" ? new Thickness(14,0,0,0) : new Thickness(0,0,14,0));
                    grip.SetValue(Border.CornerRadiusProperty, new CornerRadius(1));
                    grip.SetValue(WidthProperty, 2d); grip.SetValue(HeightProperty, 12d);
                    border.AppendChild(grip);
                }
                thumb.Template = new ControlTemplate(typeof(Thumb)) { VisualTree = border };
                System.Windows.Automation.AutomationProperties.SetName(thumb, element.Name + (kind == "start" ? " 显示起点" : kind == "end" ? " 显示终点" : " 移动显示时段"));
                var original = element.Time; double startX = 0; bool changed = false;
                thumb.DragStarted += (_, _) => { dragging = true; changed = false; original = elements.FirstOrDefault(x => x.Id == element.Id)?.Time ?? element.Time; startX = Mouse.GetPosition(canvas).X; row.Focus(); EditStarted?.Invoke(); Selected?.Invoke(element.Id); };
                thumb.DragDelta += (_, _) => {
                    var delta = (Mouse.GetPosition(canvas).X - startX) / TrackWidth * duration;
                    var time = kind == "start" ? original.ResizeStart(original.Start + delta) : kind == "end" ? original.ResizeEnd(original.End + delta, duration) : original.Move(delta, duration);
                    changed = time != original;
                    TimeChanging?.Invoke(element.Id, time);
                    var index = Array.FindIndex(elements, x => x.Id == element.Id);
                    if (index >= 0) elements[index] = elements[index] with { Time = time };
                    RefreshPositions();
                };
                thumb.DragCompleted += (_, e) => { if (e.Canceled) TimeChanging?.Invoke(element.Id,original); dragging = false; EditCompleted?.Invoke(); if (!e.Canceled && !changed) SeekRequested?.Invoke(original.Start); };
                row.Children.Add(thumb);
            }
            row.PreviewKeyDown += (_, e) => {
                if (e.Key is not (Key.Left or Key.Right)) return;
                dragging = true; EditStarted?.Invoke(); Selected?.Invoke(element.Id);
                var current = elements.First(x => x.Id == element.Id); TimeChanging?.Invoke(element.Id, current.Time.Move((e.Key == Key.Left ? -1 : 1) * (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 1 : .1), duration)); dragging = false; EditCompleted?.Invoke(); e.Handled = true;
            };
            Canvas.SetTop(row, lane * RowHeight + 3); canvas.Children.Add(row); rows[element.Id] = (row, face, label, lane);
        }
        canvas.Height = Math.Max(RowHeight, laneCount * RowHeight + 6); cursor.Height = canvas.Height; cursor.Visibility = elements.Length == 0 ? Visibility.Hidden : Visibility.Visible; canvas.Children.Add(cursor);
        if (hadFocus && selected is Guid id && rows.TryGetValue(id,out var focused)) focused.row.Focus();
    }
    void RefreshPositions()
    {
        if (elements.Length == 0) {
            canvas.Height = Math.Max(32, ActualHeight);
            slot.Width = prompt.Width = TrackWidth;
            slot.Height = canvas.Height - 8;
            Canvas.SetLeft(slot, Inset); Canvas.SetTop(slot,4);
            Canvas.SetLeft(prompt, Inset); Canvas.SetTop(prompt, (canvas.Height - 16)/2);
            prompt.Height = 16;
        }
        foreach (var element in elements) {
            if (!rows.TryGetValue(element.Id, out var entry)) continue;
            var row = entry.row;
            row.Width = Math.Max(28, X(element.Time.End) - X(element.Time.Start));
            entry.label.Visibility = row.Width < 60 ? Visibility.Collapsed : Visibility.Visible;
            ((TranslateTransform)row.RenderTransform).X = Math.Max(Inset, Math.Min(X(element.Time.Start), Inset + TrackWidth - row.Width));
        }
        SetPosition(position);
    }
}
