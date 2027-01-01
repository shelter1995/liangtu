using System.Threading;
namespace Liangtu;

// WIC cannot interrupt an active decode. Serialize per window so only the
// latest waiting request can start once the current bitmap is released.
internal sealed class PreviewDecoder
{
    readonly SemaphoreSlim gate = new(1, 1);
    CancellationTokenSource? current;
    public CancellationToken Start()
    {
        current = new CancellationTokenSource();
        return current.Token;
    }
    public void Cancel()
    {
        current?.Cancel();
        current?.Dispose();
        current = null;
    }
    public async Task<BitmapSource> Load(string path, CancellationToken token)
    {
        await gate.WaitAsync(token);
        try {
            return await Task.Run(() => {
                token.ThrowIfCancellationRequested();
                return MediaTools.LoadImage(path);
            }, token);
        } finally { gate.Release(); }
    }
}

public sealed class PreviewWindow : Window
{
    readonly App app;
    readonly List<Photo>? snapshot;
    readonly PreviewDecoder decoder = new();
    List<Photo> Pages => snapshot ?? app.Store.Items;
    BitmapSource? version;
    int pageIndex, copyRequest;
    string hint = "";
    Photo photo;
    readonly Grid body = new();
    readonly TextBlock zoom = VideoChrome.Label("");
    EditorViewport? picture;
    readonly TextBlock label = VideoChrome.Label("", 13, false), clock = VideoChrome.Label("", 12, false), status = VideoChrome.Label(""), details = VideoChrome.Label("");
    readonly VideoTimeline timeline = new(false);
    readonly Button play, previous, next, edit;
    readonly StackPanel videoControls = new();
    VideoPlayback? player;
    bool closed;
    public PreviewWindow(App app, Photo photo, IReadOnlyList<Photo>? sequence = null)
    {
        this.app = app; this.photo = photo; VideoChrome.Window(this);
        if (sequence != null) {
            var available = app.Store.Collection.ToHashSet();
            snapshot = sequence.Where(available.Contains).ToList();
        }
        previous = VideoChrome.Icon("上一项", "M15,5 L8,12 L15,19", () => Navigate(-1)); next = VideoChrome.Icon("下一项", "M9,5 L16,12 L9,19", () => Navigate(1));
        play = VideoChrome.Icon("播放 · 空格", VideoChrome.Play, () => player?.Toggle());
        edit = VideoChrome.Icon("视频裁剪", VideoChrome.Trim, () => { Close(); app.Edit(this.photo); });
        Content = BuildLayout(); timeline.SeekRequested += value => player?.Seek(value); timeline.ScrubStarted += () => player?.BeginScrub(); timeline.ScrubCompleted += () => player?.EndScrub(); KeyDown += OnKey;
        PreviewKeyDown += OnKey;
        DpiChanged += (_, _) => UpdateZoom();
        app.Store.Changed += StoreChanged;
        Closed += (_, _) => {
            closed = true;
            app.Store.Changed -= StoreChanged;
            decoder.Cancel();
            player?.Dispose();
            body.Children.Clear();
        };
        Render();
    }
    UIElement BuildLayout()
    {
        var root = new DockPanel(); var top = new DockPanel { Margin = new Thickness(14, 8, 14, 8) };
        var navigation = new StackPanel { Orientation = Orientation.Horizontal }; navigation.Children.Add(previous); navigation.Children.Add(next); navigation.Children.Add(VideoChrome.Divider()); DockPanel.SetDock(navigation, Dock.Left); top.Children.Add(navigation);
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        zoom.Margin = new Thickness(0, 0, 12, 0);
        zoom.ToolTip = "滚轮或 + / − 缩放 · 拖动平移 · 双击、F 或 Ctrl+0 适应窗口 · Ctrl+1 实际大小";
        actions.Children.Add(zoom);
        actions.Children.Add(edit);
        actions.Children.Add(VideoChrome.Icon("复制 · Ctrl+C", "@copy", () => _ = CopyCurrent()));
        actions.Children.Add(VideoChrome.Icon("用默认应用打开", VideoChrome.Open, () => app.Open(photo)));
        DockPanel.SetDock(actions, Dock.Right); top.Children.Add(actions);
        label.Margin = new Thickness(12, 0, 12, 0); top.Children.Add(label); var header = VideoChrome.Bar(top); DockPanel.SetDock(header, Dock.Top); root.Children.Add(header);
        var bottom = new StackPanel();
        var transport = new Grid { Margin = new Thickness(24, 12, 24, 0) }; transport.ColumnDefinitions.Add(new ColumnDefinition()); transport.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); transport.ColumnDefinitions.Add(new ColumnDefinition());
        clock.FontFamily = new FontFamily("Segoe UI"); VideoChrome.StyleClock(clock); transport.Children.Add(clock);
        var controls = new StackPanel { Orientation = Orientation.Horizontal }; controls.Children.Add(VideoChrome.Icon("后退 1 秒 · ←", VideoChrome.Back, () => player?.Seek((player?.Position ?? 0) - 1))); controls.Children.Add(play); controls.Children.Add(VideoChrome.Icon("前进 1 秒 · →", VideoChrome.Forward, () => player?.Seek((player?.Position ?? 0) + 1))); Grid.SetColumn(controls, 1); transport.Children.Add(controls);
        details.HorizontalAlignment = HorizontalAlignment.Right; Grid.SetColumn(details, 2); transport.Children.Add(details); videoControls.Children.Add(transport);
        timeline.Margin = new Thickness(24, 0, 24, 4); videoControls.Children.Add(timeline); bottom.Children.Add(videoControls);
        status.Margin = new Thickness(24, 8, 24, 12); bottom.Children.Add(status); var footer = VideoChrome.Bar(bottom, true); DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer); root.Children.Add(body); return root;
    }
    void Navigate(int step)
    {
        var index = Pages.IndexOf(photo);
        var target = index + step;
        if (index < 0 || target < 0 || target >= Pages.Count) return;
        photo = Pages[target];
        Render();
    }
    void UpdateNavigation()
    {
        pageIndex = Pages.IndexOf(photo);
        var prefix = Pages.Count > 1 && pageIndex >= 0 ? $"{pageIndex + 1} / {Pages.Count} · " : "";
        label.Text = prefix + Path.GetFileName(photo.Path);
        previous.IsEnabled = pageIndex > 0;
        next.IsEnabled = pageIndex >= 0 && pageIndex < Pages.Count - 1;
    }
    void StoreChanged(Photo? _)
    {
        if (closed) return;
        var index = pageIndex;
        if (snapshot != null) {
            var available = app.Store.Collection.ToHashSet();
            index = snapshot.Take(pageIndex).Count(available.Contains);
            snapshot.RemoveAll(p => !available.Contains(p));
        }
        if (!app.Store.Collection.Contains(photo)) {
            if (Pages.Count == 0 || index < 0) { Close(); return; }
            photo = Pages[Math.Min(index, Pages.Count - 1)];
            Render();
        } else if (!ReferenceEquals(version, photo.Image)) Render();
        else UpdateNavigation();
    }
    void Render()
    {
        decoder.Cancel();
        ++copyRequest;
        version = photo.Image;
        player?.Dispose(); player = null; body.Children.Clear();
        picture?.EndPan();
        picture = null;
        zoom.Visibility = photo.Video ? Visibility.Collapsed : Visibility.Visible;
        Title = Path.GetFileName(photo.Path) + " — 预览"; label.ToolTip = photo.Path;
        UpdateNavigation();
        VideoChrome.Hint(edit, photo.Video ? "视频裁剪" : "图片标注"); edit.Content = VideoChrome.Glyph(photo.Video ? VideoChrome.Trim : VideoChrome.Annotate); timeline.SetDuration(0); clock.Text = "正在载入…"; details.Text = "";
        videoControls.Visibility = photo.Video ? Visibility.Visible : Visibility.Collapsed;
        if (photo.Video)
        {
            status.Text = hint = "空格播放 / 暂停 · ← / → 1 秒 · Shift + ← / → 0.1 秒 · Ctrl+C 复制 · Esc 关闭";
            var current = player = new VideoPlayback(photo.Path, true); body.Children.Add(current.Media);
            current.Opened += () => { if (closed || player != current) return; timeline.SetDuration(current.Duration); details.Text = $"{current.Media.NaturalVideoWidth} × {current.Media.NaturalVideoHeight}"; };
            current.Changed += () => {
                if (closed || player != current) return; timeline.SetPosition(current.Position); clock.Text = VideoRange.Format(current.Position) + " / " + VideoRange.Format(current.Duration);
                var name = current.Playing ? "暂停 · 空格" : "播放 · 空格";
                if (!Equals(play.ToolTip, name)) { play.Content = VideoChrome.Glyph(current.Playing ? VideoChrome.Pause : VideoChrome.Play); VideoChrome.Hint(play, name); } play.IsEnabled = current.Ready;
            };
            current.Failed += message => { if (closed || player != current) return; status.Text = message; timeline.IsEnabled = false; }; play.IsEnabled = false;
        }
        else
        {
            status.Text = hint = "← / → 切换图片 · 滚轮缩放 · 拖动平移 · 双击或 F 适应 · Ctrl+1 实际大小 · Ctrl+C 复制 · 空格 / Esc 关闭";
            var image = new Image { Source = version, Stretch = Stretch.Fill };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            var canvas = new Canvas();
            canvas.Children.Add(image);
            picture = new EditorViewport(canvas) { PanMode = true };
            picture.Changed += UpdateZoom;
            body.Children.Add(picture);
            SetPictureSize(image, version);
            _ = LoadPicture(image, photo.Path, decoder.Start());
        }
    }
    void SetPictureSize(Image target, BitmapSource bitmap)
    {
        target.Width = bitmap.PixelWidth;
        target.Height = bitmap.PixelHeight;
        picture!.SetImageSize(bitmap.PixelWidth, bitmap.PixelHeight);
    }
    void UpdateZoom()
    {
        if (picture == null) return;
        zoom.Text = $"{picture.Zoom * VisualTreeHelper.GetDpi(picture).DpiScaleX * 100:0.#}%";
    }
    protected override void OnPreviewMouseDoubleClick(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseDoubleClick(e);
        if (e.ChangedButton != MouseButton.Left || picture?.IsMouseOver != true) return;
        picture.EndPan();
        picture.Fit();
        e.Handled = true;
    }
    async Task LoadPicture(Image target, string path, CancellationToken token)
    {
        try {
            var bitmap = await decoder.Load(path, token);
            if (token.IsCancellationRequested) return;
            target.Source = bitmap;
            SetPictureSize(target, bitmap);
        } catch (Exception e) {
            if (!token.IsCancellationRequested && status.Text == hint) status.Text = "无法预览：" + e.Message;
        }
    }
    internal async Task CopyCurrent()
    {
        var request = ++copyRequest;
        var source = photo;
        bool published = false;
        bool Active() => !closed && request == copyRequest;
        void OnCopied(Photo p) {
            if (p != source || !Active()) return;
            published = true;
            status.Text = "已复制";
        }
        status.Text = "正在复制…";
        app.Store.Copied += OnCopied;
        try {
            var outcome = await app.Store.Copy(source);
            if (Active()) status.Text = outcome switch {
                CopyOutcome.Published => "已复制",
                CopyOutcome.Superseded => "剪贴板已被其他应用更新，请重试",
                _ => hint
            };
        } catch {
            if (Active()) status.Text = published ? "已复制 · 请保持晾图运行以完成粘贴" : "复制失败，请重试";
        } finally { app.Store.Copied -= OnCopied; }
    }
    void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control) { if (!e.IsRepeat) _ = CopyCurrent(); }
        else if (e.Key == Key.Escape) Close();
        else if (e.Key == Key.Space) { if (photo.Video) player?.Toggle(); else Close(); }
        else if (e.Key is Key.Left or Key.Right) {
            var direction = e.Key == Key.Left ? -1 : 1;
            if (player != null) player.Seek(player.Position + direction * (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? .1 : 1));
            else Navigate(direction);
        }
        else if (picture != null) {
            var mods = Keyboard.Modifiers;
            if (e.Key == Key.F && mods == ModifierKeys.None || e.Key is Key.D0 or Key.NumPad0 && mods == ModifierKeys.Control) picture.Fit();
            else if (e.Key is Key.D1 or Key.NumPad1 && mods == ModifierKeys.Control) picture.SetZoom(1 / VisualTreeHelper.GetDpi(picture).DpiScaleX);
            else if (e.Key is Key.Add or Key.OemPlus) picture.ZoomBy(1.25);
            else if (e.Key is Key.Subtract or Key.OemMinus) picture.ZoomBy(.8);
            else return;
        }
        else return; e.Handled = true;
    }
}
