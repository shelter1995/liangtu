using System.Windows.Interop;
using System.Windows.Media.Animation;
using PixelRect = System.Drawing.Rectangle;
namespace Liangtu;

public sealed class PinnedImageWindow : Window
{
    readonly App app;
    readonly Photo photo;
    readonly Image picture = new() { Stretch = Stretch.Uniform };
    const string DefaultFeedback = "滚轮缩放 · 拖动图片移动";
    const string CopiedFeedback = "已复制 · 滚轮缩放";
    readonly TextBlock feedback = Theme.Text(DefaultFeedback, 11, Theme.Muted);
    int copyRequest;
    bool copying, published;
    readonly DockPanel tools = new() { LastChildFill=false };
    readonly MaterialPanel surface;
    BitmapSource thumbnail;
    BitmapSource? pendingPicture;
    int loadGeneration;
    bool closed, standby;
    internal bool IsStandby => standby && !closed;
    internal bool Matches(Photo candidate) => IsStandby && ReferenceEquals(thumbnail, candidate.Image);
    internal void PrepareForHold(System.Windows.Forms.Screen screen)
    {
        standby = true;
        ReturnOnClose = false;
        ShowOn(screen, deferPresentation: true);
        UpdateLayout();
    }
    internal void AcceptHold()
    {
        standby = false;
        ReturnOnClose = true;
    }
    internal bool ReturnOnClose { get; private set; } = true;
    internal Rect? LastPictureBounds { get; private set; }
    double aspect;
    bool initialSizeApplied, userZoomed;
    bool returnQueued;
    bool transferControls;
    internal bool Returning { get; private set; }
    internal Photo Photo => photo;
    public PinnedImageWindow(App app, Photo photo)
    {
        this.app = app; this.photo = photo; thumbnail = photo.Image;
        Title = Path.GetFileName(photo.Path) + " · 贴图"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false; ShowActivated = false;
        Theme.WindowStyle(this); Background = Brushes.Transparent;
        aspect = (double)photo.ThumbnailWidth / photo.ThumbnailHeight;
        var layout = new DockPanel(); surface = (MaterialPanel)Theme.Panel(layout); surface.SetResourceReference(Border.PaddingProperty, "PinInset"); surface.SetResourceReference(Border.CornerRadiusProperty, "PinRadius"); Content = surface;
        var returnButton = Theme.Button("挂回绳子", () => app.ReturnToLine(photo)); returnButton.Padding = new Thickness(8, 3, 8, 3); returnButton.MinHeight = 30; returnButton.FontSize = 12; returnButton.ToolTip = "挂回晾衣绳 · Esc"; tools.Children.Add(returnButton);
        var basketButton = ToolbarVisual.Button("放入篮子（不挂回）", "@basket", () => app.PutPinInBasket(photo));
        basketButton.Content = new BasketVisual { Width = 20, Height = 20, Compact = true }; tools.Children.Add(basketButton);
        tools.Children.Add(ToolbarVisual.Button("复制图片", "@copy", async () => await Copy()));
        tools.Children.Add(ToolbarVisual.Button("编辑图片", "@annotate", () => app.Edit(photo)));
        var close = ToolbarVisual.Button("关闭并挂回绳子 · Esc", "M6,6 L18,18 M18,6 L6,18", Close); DockPanel.SetDock(close, Dock.Right); tools.Children.Add(close);
        DockPanel.SetDock(tools, Dock.Top); layout.Children.Add(tools);
        feedback.Margin = new Thickness(5, 4, 5, 2); feedback.TextTrimming = TextTrimming.CharacterEllipsis; DockPanel.SetDock(feedback, Dock.Bottom); layout.Children.Add(feedback);
        picture.Source = thumbnail; RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality); layout.Children.Add(picture);
        picture.Cursor = Cursors.SizeAll;
        picture.MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) { app.Edit(photo); e.Handled = true; return; } try { DragMove(); } catch (InvalidOperationException) { } e.Handled = true; };
        MouseWheel += (_, e) => { userZoomed = true; Zoom(e.Delta > 0 ? 1.12 : 1 / 1.12); e.Handled = true; };
        MouseRightButtonUp += (_, e) => { NativeMenu.Show(app.PhotoMenu(photo, PhotoMenuContext.Pinned, this), this); e.Handled = true; };
        KeyDown += async (_, e) => {
            if (e.Key == Key.Escape) Close();
            else if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control) await Copy();
            else if (e.Key == Key.Add || e.Key == Key.OemPlus) { userZoomed = true; Zoom(1.12); }
            else if (e.Key == Key.Subtract || e.Key == Key.OemMinus) { userZoomed = true; Zoom(1 / 1.12); }
            else return; e.Handled = true;
        };
        app.Store.Changed += StoreChanged;
        app.Store.Copied += OnCopied;
        Closing += (_, e) => {
            LastPictureBounds = PictureBounds();
            if(ReturnOnClose&&app.CanDeferPinReturn(photo)) {
                e.Cancel=true;
                if(returnQueued||Returning)return;
                returnQueued=true;
                Dispatcher.BeginInvoke(()=>{returnQueued=false;if(!closed)app.ReturnToLine(photo);},DispatcherPriority.Input);
            }
        };
        Closed += (_, _) => {
            closed = true; ++loadGeneration;
            app.Store.Changed -= StoreChanged;
            app.Store.Copied -= OnCopied;
        };
        _ = LoadPicture();
    }
    internal Rect? PictureBounds()
    {
        if (!IsVisible || picture.ActualWidth < 1 || picture.ActualHeight < 1) return null;
        // Image.Stretch=Uniform may letterbox; return the visible image rectangle.
        var w = Math.Min(picture.ActualWidth, picture.ActualHeight * aspect); var h = w / aspect;
        var top = new Point((picture.ActualWidth - w) / 2, (picture.ActualHeight - h) / 2);
        return new Rect(picture.PointToScreen(top), picture.PointToScreen(new Point(top.X + w, top.Y + h)));
    }
    internal PinAppearance? CaptureAppearance(bool includeControls=true)
    {
        UpdateLayout();
        if(PictureBounds() is not Rect physical||physical.Width<1||physical.Height<1)return null;
        var w=Math.Min(picture.ActualWidth,picture.ActualHeight*aspect);var h=w/aspect;
        var top=picture.TranslatePoint(new Point((picture.ActualWidth-w)/2,(picture.ActualHeight-h)/2),this);
        var imageRect=new Rect(top,new Size(w,h));var controls=new DrawingGroup();
        using(var dc=controls.Open()) {
            if(includeControls) { Capture(tools);Capture(feedback); }
            void Capture(FrameworkElement element) {
                if(element.ActualWidth<1||element.ActualHeight<1)return;
                var branch=new DrawingGroup();using(var paint=branch.Open()) {
                    paint.PushTransform(Matrix(element.TransformToAncestor(this)));CaptureBranch(element,paint);paint.Pop();
                }
                dc.DrawDrawing(branch);
            }
        }
        controls=controls.CloneCurrentValue();if(controls.CanFreeze)controls.Freeze();
        return new PinAppearance(surface.CaptureChrome(),controls,new Size(ActualWidth,ActualHeight),imageRect,
            physical.Width/w,physical.Height/h,surface.CornerRadius.TopLeft,(BitmapSource)picture.Source);
    }
    static MatrixTransform Matrix(GeneralTransform transform)
    {
        var origin=transform.Transform(new Point());var x=transform.Transform(new Point(1,0))-origin;var y=transform.Transform(new Point(0,1))-origin;
        return new MatrixTransform(new Matrix(x.X,x.Y,y.X,y.Y,origin.X,origin.Y));
    }
    static void CaptureBranch(Visual visual,DrawingContext dc)
    {
        if(visual is UIElement element&&element.Visibility!=Visibility.Visible)return;
        dc.PushOpacity(VisualTreeHelper.GetOpacity(visual));var mask=VisualTreeHelper.GetOpacityMask(visual);if(mask!=null)dc.PushOpacityMask(mask);var clip=VisualTreeHelper.GetClip(visual);
        if(clip!=null)dc.PushClip(clip);
        var drawing=VisualTreeHelper.GetDrawing(visual);if(drawing!=null)dc.DrawDrawing(drawing);
        for(var i=0;i<VisualTreeHelper.GetChildrenCount(visual);i++) if(VisualTreeHelper.GetChild(visual,i) is Visual child) {
            dc.PushTransform(Matrix(child.TransformToAncestor(visual)));CaptureBranch(child,dc);dc.Pop();
        }
        if(clip!=null)dc.Pop();if(mask!=null)dc.Pop();dc.Pop();
    }
    internal void CloseWithoutReturn() { if(closed)return;ReturnOnClose = false; Close(); }
    internal void BeginReturn() { Returning=true;IsHitTestVisible=false;foreach(var element in new UIElement[]{tools,feedback}) {var opacity=element.Opacity;element.BeginAnimation(OpacityProperty,null);element.Opacity=opacity;} }
    internal void PresentTransferDestination()
    {
        if (closed) return;
        if (pendingPicture is { } bitmap) {
            picture.Source = bitmap;
            aspect = (double)bitmap.PixelWidth / bitmap.PixelHeight;
            pendingPicture = null;
        }
        BeginAnimation(OpacityProperty,null);
        Opacity=1;
    }
    internal void FinishTransfer()
    {
        if(closed)return;PresentTransferDestination();IsHitTestVisible=true;
        if(!transferControls)return;transferControls=false;
        foreach(var element in new UIElement[]{tools,feedback}) {
            element.Opacity=1;
            if(!SystemParameters.ClientAreaAnimation)continue;
            var clock=new DoubleAnimation(0,1,TimeSpan.FromSeconds(.12)){FillBehavior=FillBehavior.Stop}.CreateClock();
            element.ApplyAnimationClock(OpacityProperty,clock);clock.Controller!.SeekAlignedToLastTick(TimeSpan.Zero,TimeSeekOrigin.BeginTime);
        }
    }
    public void ShowOn(System.Windows.Forms.Screen screen,bool deferPresentation=false)
    {
        var scale = Native.Dpi(screen); var area = screen.WorkingArea;
        // A slow disk must never stall the dispatcher or move a flight endpoint.
        var (width, height) = photo.CachedPixelSize ?? (photo.ThumbnailWidth, photo.ThumbnailHeight);
        ApplyInitialSize(width, height, area.Width / scale, area.Height / scale, scale);
        if (!deferPresentation && photo.CachedPixelSize == null) initialSizeApplied = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        SourceInitialized += (_, _) => {
            var hwnd = new WindowInteropHelper(this).Handle;
            var bounds = ScreenPixels.WindowBounds(area, Width, Height, scale);
            Native.SetWindowPos(hwnd, new IntPtr(-1), bounds.X, bounds.Y, bounds.Width, bounds.Height, 0x10);
        };
        if(deferPresentation) { Opacity=0;IsHitTestVisible=false;transferControls=true;tools.Opacity=feedback.Opacity=0; }
        Show();
        if (!deferPresentation&&SystemParameters.ClientAreaAnimation) BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(.18)));
    }
    Size ChromeSize()
    {
        static double HeightOf(FrameworkElement element)
        {
            if (element.ActualHeight > 0)
                return element.ActualHeight + element.Margin.Top + element.Margin.Bottom;
            // Before the first Show, DesiredSize already includes margins.
            element.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return element.DesiredSize.Height;
        }
        var pad = surface.Padding;
        var edge = surface.BorderThickness;
        return new Size(pad.Left + pad.Right + edge.Left + edge.Right,
            pad.Top + pad.Bottom + edge.Top + edge.Bottom + HeightOf(tools) + HeightOf(feedback));
    }
    static Size FitPicture(double imageWidth, double aspect, Size chrome, double maxWidth, double maxHeight)
    {
        var width = Math.Max(1, Math.Min(imageWidth, Math.Min(maxWidth - chrome.Width, (maxHeight - chrome.Height) * aspect)));
        return new Size(Math.Min(maxWidth, Math.Max(280, width + chrome.Width)), Math.Min(maxHeight, width / aspect + chrome.Height));
    }
    void ApplyInitialSize(int pixelWidth, int pixelHeight, double workWidth, double workHeight, double dpi)
    {
        if (initialSizeApplied || userZoomed || pixelWidth <= 0 || pixelHeight <= 0) return;
        aspect = pixelWidth / (double)pixelHeight;
        var size = FitPicture(pixelWidth / dpi, aspect, ChromeSize(), workWidth * .8, workHeight * .8);
        Width = size.Width;
        Height = size.Height;
        initialSizeApplied = true;
    }
    internal static PixelRect ZoomBounds(PixelRect current, PixelRect area, double dpi, Size chrome, double aspect, double factor)
    {
        // Scale only the image. A portrait can be much narrower than the toolbar.
        var imageWidth = Math.Min(current.Width / dpi - chrome.Width, (current.Height / dpi - chrome.Height) * aspect);
        var size = FitPicture(Math.Max(1, imageWidth * factor), aspect, chrome, area.Width / dpi, area.Height / dpi);
        var width = Math.Clamp((int)Math.Round(size.Width * dpi), 1, area.Width);
        var height = Math.Clamp((int)Math.Round(size.Height * dpi), 1, area.Height);
        var x = Math.Clamp(current.Left + (current.Width - width) / 2, area.Left, area.Right - width);
        var y = Math.Clamp(current.Top + (current.Height - height) / 2, area.Top, area.Bottom - height);
        return new PixelRect(x, y, width, height);
    }
    internal void Zoom(double factor)
    {
        if (!double.IsFinite(factor) || factor <= 0) return;
        var hwnd = new WindowInteropHelper(this).Handle;
        if (!Native.GetWindowRect(hwnd, out var rect)) return;
        var screen = System.Windows.Forms.Screen.FromHandle(hwnd);
        var current = PixelRect.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
        var bounds = ZoomBounds(current, screen.WorkingArea, Native.Dpi(screen), ChromeSize(), aspect, factor);
        Native.SetWindowPos(hwnd, IntPtr.Zero, bounds.X, bounds.Y, bounds.Width, bounds.Height, 0x14);
    }
    void OnCopied(Photo p)
    {
        if (closed || !copying || p != photo) return;
        published = true;
        feedback.Text = CopiedFeedback;
    }
    internal async Task Copy()
    {
        var request = ++copyRequest;
        copying = true;
        published = false;
        feedback.Text = "正在复制…";
        try
        {
            var outcome = await app.Store.Copy(photo);
            if (closed || request != copyRequest) return;
            feedback.Text = outcome switch {
                CopyOutcome.Published => CopiedFeedback,
                CopyOutcome.Superseded => "剪贴板已被其他应用更新，请重试",
                _ => DefaultFeedback
            };
        }
        catch
        {
            if (!closed && request == copyRequest)
                feedback.Text = published ? "已复制 · 请保持晾图运行以完成粘贴" : "复制失败，请重试";
        }
        finally { if (request == copyRequest) copying = false; }
    }
    void StoreChanged(Photo? changed)
    {
        if (standby) return;
        if (!app.Store.Collection.Contains(photo) || app.Store.Items.Contains(photo)&&!Returning) { CloseWithoutReturn(); return; }
        if (!ReferenceEquals(thumbnail, photo.Image)) { thumbnail = photo.Image; _ = LoadPicture(); }
    }
    async Task LoadPicture()
    {
        var generation = ++loadGeneration;
        pendingPicture = null;
        try {
            var bitmap = await Task.Run(() => MediaTools.LoadImage(photo.Path));
            if (closed || generation != loadGeneration) return;
            photo.CachedPixelSize = (bitmap.PixelWidth, bitmap.PixelHeight);
            // Uniform stretch can remeasure the image even when the HWND size
            // is fixed. Publish the full resolution only at the handoff.
            if (transferControls && !standby) { pendingPicture = bitmap; return; }
            picture.Source = bitmap;
            aspect = (double)bitmap.PixelWidth / bitmap.PixelHeight;
            if (IsVisible && !initialSizeApplied) {
                var screen = System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(this).Handle);
                var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
                ApplyInitialSize(bitmap.PixelWidth,bitmap.PixelHeight,screen.WorkingArea.Width/dpi,screen.WorkingArea.Height/dpi,dpi);
            }
        } catch (Exception e) {
            if (!closed && generation == loadGeneration && !copying && feedback.Text == DefaultFeedback)
                feedback.Text = "无法载入：" + e.Message;
        }
    }
}
