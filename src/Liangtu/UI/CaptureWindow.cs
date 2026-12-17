using ShapePath = System.Windows.Shapes.Path;
using System.Windows.Interop;
namespace Liangtu;

public sealed class CaptureWindow : Window
{
    readonly Canvas canvas = new();
    readonly BitmapSource screenshot;
    readonly System.Drawing.Rectangle bounds;
    readonly Action<BitmapSource, Rect> done;
    System.Drawing.Point? start;
    bool placing;
    public CaptureWindow(Action<BitmapSource, Rect> done, BitmapSource? testImage = null, System.Drawing.Rectangle? testBounds = null)
    {
        this.done = done;
        bounds = testBounds ?? System.Windows.Forms.SystemInformation.VirtualScreen;
        screenshot = testImage ?? Native.Capture(bounds);
        if (screenshot.PixelWidth != bounds.Width || screenshot.PixelHeight != bounds.Height) throw new ArgumentException("Capture must match physical desktop pixels");
        var initialDpi = Native.Dpi(System.Windows.Forms.Screen.FromRectangle(bounds));
        Width = bounds.Width / initialDpi; Height = bounds.Height / initialDpi;
        Title = "晾图 · 框选截图"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
        Topmost = true; ShowInTaskbar = false; Cursor = Cursors.Cross;
        Background = new ImageBrush(screenshot) { Stretch = Stretch.Fill }; Content = canvas;
        var desktop = new RectangleGeometry();
        var hole = new RectangleGeometry();
        var shade = new ShapePath {
            Data = new CombinedGeometry(GeometryCombineMode.Exclude, desktop, hole),
            Fill = new SolidColorBrush(Color.FromArgb(60, 0, 0, 0))
        };
        canvas.Children.Add(shade);
        canvas.Children.Add(new ShapePath { Data = hole, Stroke = Brushes.White, StrokeThickness = 1 });
        var help = new TextBlock { Text = "拖动选择截图区域 · 右键或 Esc 取消", FontFamily = Theme.Font, Foreground = Brushes.White, Background = Theme.Brush("#D0202125"), Padding = new Thickness(16, 9, 16, 9), FontSize = 14 };
        canvas.Children.Add(help);
        var dimensions = new TextBlock { FontFamily = Theme.Font, Foreground = Brushes.White, FontSize = 13 };
        var badge = new Border { Child = dimensions, Padding = new Thickness(8, 4, 8, 4), CornerRadius = new CornerRadius(4),
            Background = Theme.Brush("#E0202125"), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
        canvas.Children.Add(badge);
        var monitor = System.Windows.Forms.Screen.FromPoint(Pointer()).Bounds;
        var screens = System.Windows.Forms.Screen.AllScreens.Select(s => s.Bounds).ToArray();
        var origin = bounds.Contains(monitor.Location) ? monitor.Location : bounds.Location;
        void PositionHelp()
        {
            if (!IsVisible) return;
            var corner = canvas.PointFromScreen(new Point(origin.X, origin.Y));
            Canvas.SetLeft(help, corner.X + 40);
            Canvas.SetTop(help, corner.Y + 40);
        }
        SourceInitialized += (_, _) => Place(); Loaded += (_, _) => { Place(); PositionHelp(); Activate(); };
        DpiChanged += (_, _) => { if (!placing) Dispatcher.BeginInvoke(() => { if (IsVisible) { Place(); PositionHelp(); } }, DispatcherPriority.Loaded); };
        canvas.SizeChanged += (_, e) => desktop.Rect = new Rect(e.NewSize);
        MouseLeftButtonDown += (_, e) => { start = Pointer(); canvas.CaptureMouse(); e.Handled = true; };
        MouseMove += (_, _) => {
            if (start is not System.Drawing.Point first) return;
            var physical = ScreenPixels.Selection(first, Pointer(), bounds);
            var a = canvas.PointFromScreen(new Point(physical.Left, physical.Top));
            var b = canvas.PointFromScreen(new Point(physical.Right, physical.Bottom));
            hole.Rect = new Rect(a, b);
            help.Visibility = Visibility.Collapsed;
            dimensions.Text = $"{physical.Width} × {physical.Height} px";
            badge.Visibility = Visibility.Visible;
            badge.Measure(canvas.RenderSize);
            var size = badge.DesiredSize;
            // Staggered monitors can leave gaps inside the virtual desktop.
            var screen = screens.FirstOrDefault(s => s.Contains(physical.Location), monitor);
            var visible = System.Drawing.Rectangle.Intersect(screen, bounds);
            if (visible.IsEmpty) visible = bounds;
            var min = canvas.PointFromScreen(new Point(visible.Left, visible.Top));
            var max = canvas.PointFromScreen(new Point(visible.Right, visible.Bottom));
            var y = a.Y - size.Height - 6;
            if (y < min.Y) y = b.Y + 6 + size.Height <= max.Y ? b.Y + 6 : a.Y + 6;
            Canvas.SetLeft(badge, Math.Clamp(a.X, min.X, Math.Max(min.X, max.X - size.Width)));
            Canvas.SetTop(badge, Math.Clamp(y, min.Y, Math.Max(min.Y, max.Y - size.Height)));
        };
        MouseLeftButtonUp += (_, e) => {
            if (start is not System.Drawing.Point first) return;
            var physical = ScreenPixels.Selection(first, Pointer(), bounds); start = null; canvas.ReleaseMouseCapture();
            var image = Crop(screenshot, bounds, physical); Close();
            if (image != null) done(image, new Rect(physical.Left, physical.Top, physical.Width, physical.Height));
            e.Handled = true;
        };
        MouseRightButtonDown += (_, e) => { e.Handled = true; Close(); };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        Closed += (_, _) => { start = null; if (Mouse.Captured == canvas) canvas.ReleaseMouseCapture(); };
    }
    void Place()
    {
        if (placing) return;
        placing = true;
        try { Native.SetWindowPos(new WindowInteropHelper(this).Handle, new IntPtr(-1), bounds.Left, bounds.Top, bounds.Width, bounds.Height, 0x10); }
        finally { placing = false; }
    }
    static System.Drawing.Point Pointer() { Native.GetCursorPos(out var point); return new(point.X, point.Y); }
    internal static BitmapSource? Crop(BitmapSource source, System.Drawing.Rectangle desktop, System.Drawing.Rectangle selection)
    {
        var rect = System.Drawing.Rectangle.Intersect(desktop, selection);
        if (rect.Width < 3 || rect.Height < 3) return null;
        var bitmap = new CroppedBitmap(source, new Int32Rect(rect.X - desktop.X, rect.Y - desktop.Y, rect.Width, rect.Height)); bitmap.Freeze(); return bitmap;
    }
}
