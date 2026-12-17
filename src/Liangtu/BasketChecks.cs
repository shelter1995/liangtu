using System.Reflection;
using System.Windows.Media.Animation;
namespace Liangtu;

internal static class BasketChecks
{
    [STAThread]
    public static int Main(string[] args)
    {
        Settings.Root = Path.GetFullPath(args[0]); Directory.CreateDirectory(Settings.Inbox); Directory.CreateDirectory(Path.Combine(Settings.Root, "ui"));
        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Startup += async (_, _) => {
            var log = new List<string>();
            void Check(string name, Action run) { try { run(); log.Add("PASS " + name); } catch (Exception e) { log.Add("FAIL " + name + ": " + e); } }
            void Assert(bool value, string message) { if (!value) throw new Exception(message); }
            try {
                // A stationary pointer at the top edge must not reveal the hidden arrival fixture.
                var settings = new Settings { Sounds = false, Welcomed = true, CollectionRevision = 1, HoverReveal = false };
                typeof(App).GetProperty(nameof(App.Settings))!.SetValue(app, settings);
                typeof(App).GetProperty(nameof(App.TestMode))!.SetValue(app, true);
                var store = new Store(settings); typeof(App).GetProperty(nameof(App.Store))!.SetValue(app, store);
                var line = new LineWindow(app); typeof(App).GetProperty(nameof(App.Line))!.SetValue(app, line);
                var path = Path.Combine(Settings.Inbox, "界面参考.png"); CreateSample(path); await store.Add(path);
                var path2 = Path.Combine(Settings.Inbox, "操作说明.png"); File.Copy(path, path2, true); await store.Add(path2);
                var photo = store.Items[0]; store.TakeDown(photo);
                await CheckCopyFeedback(app, Check);
                await CheckBasketExperience(app, Check);
                var basket = new BasketWindow(app);
                Check("basket immediately explains empty selection", () =>
                    Assert(Descendants((DependencyObject)basket.Content).OfType<TextBlock>()
                        .Any(t => t.Text == "选择一项查看大图；按 Ctrl / Shift 多选。"), "Missing guidance"));
                Check("basket filters and preserves multiple selection on store changes", () => {
                    Assert(basket.MediaList.Items.Count == 2, "All count");
                    basket.MediaList.SelectAll(); store.Persist(); basket.Refresh(); Assert(basket.MediaList.SelectedItems.Count == 2, "Selection lost");
                    basket.PendingFilter.IsChecked = true; Assert(basket.MediaList.Items.Count == 1, "Pending count");
                    basket.SearchBox.Text = "not-found"; Assert(basket.MediaList.Items.Count == 0, "Search"); basket.SearchBox.Text = "";
                    basket.MediaList.SelectedIndex = 0;
                });
                await Task.Delay(150);
                Check("basket renders at desktop and compact sizes", () => {
                    Render(basket, "basket.png", 1000, 640); Render(basket, "basket-compact.png", 640, 460);
                });
                Check("pin single instance and close keeps media; return remounts", () => {
                    app.Pin(photo); app.Pin(photo); Assert(app.PinCount == 1 && !store.Items.Contains(photo), "Pin duplicated or still mounted");
                    var pinned = app.Windows.OfType<PinnedImageWindow>().Single(); Assert(pinned.Topmost, "Not topmost");
                    pinned.Zoom(1.12); Assert(double.IsFinite(pinned.Width) && pinned.Width > 0, "Invalid zoom");
                    Render(pinned, "pin.png", 420, 340);
                    app.SetGameDoNotDisturb(true); Assert(!pinned.IsVisible, "DND pin remains visible");
                    app.SetGameDoNotDisturb(false); Assert(pinned.IsVisible, "DND pin not restored");
                    pinned.Close(); Assert(app.PinCount == 0 && store.Collection.Contains(photo) && store.Items.Contains(photo) && File.Exists(photo.Path), "Closing must hang the photo back on the rope");
                    app.Pin(photo); app.ReturnToLine(photo); Assert(app.PinCount == 0 && store.Items.Contains(photo), "Return failed");
                });
                Check("explicit mounting closes a corresponding pin", () => { app.Pin(photo); store.Mount(photo); Assert(app.PinCount == 0, "Pin survived remount"); });
                Check("reveal reverses retract without jumping to hidden origin", () => {
                    var slide = new TranslateTransform(0, 0); var retract = LineMotion.Retract(slide, -220);
                    retract.Controller!.SeekAlignedToLastTick(TimeSpan.FromSeconds(.12), TimeSeekOrigin.BeginTime); var before = slide.Y;
                    var reveal = LineMotion.Reveal(slide, -220, false); reveal.Controller!.SeekAlignedToLastTick(TimeSpan.Zero, TimeSeekOrigin.BeginTime);
                    Assert(Math.Abs(slide.Y - before) < .01, "Reversal jumped");
                    reveal.Controller!.SeekAlignedToLastTick(TimeSpan.FromSeconds(1), TimeSeekOrigin.BeginTime); Assert(Math.Abs(slide.Y) < .01, "Did not settle");
                });
                await ShelfVisualChecks.Run(app, photo, Check);
                await ChoreographyChecks.Run(app, photo, Check);
                TextChecks.Run(app, photo, Check);
                var editor = new EditorWindow(app, photo); editor.SelectTool("文字"); editor.BeginStroke(new Point(90, 100));
                var input = Descendants(editor.Content as DependencyObject).OfType<TextBox>().Single(t => t.AcceptsReturn); input.Text = "在这里输入文字\n拖动移动柄调整位置"; editor.CommitText();
                Check("inline text uses dashed selection frame", () => { Assert(Descendants(editor.Content as DependencyObject).OfType<TextSelectionFrame>().Any(), "Missing frame"); Render(editor, "editor.png", 1120, 740); });
                for (int i = 0; i < 30; i++) editor.Undo(); editor.Close(); basket.Close(); line.Close();
            } catch (Exception e) { log.Add("FAIL runner: " + e); }
            await File.WriteAllLinesAsync(Path.Combine(Settings.Root, "results.txt"), log);
            foreach (Window w in app.Windows.Cast<Window>().ToArray()) {
                File.AppendAllText(Path.Combine(Settings.Root, "cleanup.txt"), "Closing " + w.GetType().Name + ": " + w.Title + Environment.NewLine);
                if (w is EditorWindow remaining) for (int i = 0; i < 100; i++) remaining.Undo();
                w.Close();
                File.AppendAllText(Path.Combine(Settings.Root, "cleanup.txt"), "Closed" + Environment.NewLine);
            }
            app.Shutdown(log.Any(l => l.StartsWith("FAIL")) ? 1 : 0);
        };
        return app.Run();
    }
    static async Task CheckBasketExperience(App app, Action<string, Action> check)
    {
        var original = app.Store;
        var originalTheme = Theme.SelectedId;
        var property = typeof(App).GetProperty(nameof(App.Store))!;
        var store = new Store(app.Settings, new ClipboardWriter(), recycleFile: _ => { });
        var thumbnail = original.Collection[0].Image;
        var video = new Photo { Path = "deferred.mp4", Image = thumbnail, NeedsThumbnail = true, ThumbnailAttempt = DateTime.UtcNow };
        store.Collection.Add(video);
        for (int i = 0; i < 90; i++) {
            var path = Path.Combine(Settings.Inbox, $"gallery-{i}.png");
            File.Copy(original.Collection[0].Path, path, true);
            store.Collection.Add(new Photo { Path = path, Image = thumbnail });
        }
        property.SetValue(app, store);
        var basket = new BasketWindow(app);
        var list = basket.MediaList;
        IEnumerable<T> Controls<T>() => Descendants((DependencyObject)basket.Content).OfType<T>();
        Button ActionButton(string name) => Controls<Button>().Single(b => Equals(b.Content, name));
        try {
            list.SelectedIndex = list.Items.Count - 1;
            var inspector = Controls<Image>().Single(i => i.Source == thumbnail);
            await Dispatcher.Yield(DispatcherPriority.Background);
            // Simulate the deferred thumbnail completion without a codec or Store.Changed.
            var frame = original.Collection[1].Image;
            video.Image = frame;
            video.NeedsThumbnail = false;
            check("pending video updates the inspector on Image notification", () => {
                if (frame == thumbnail || inspector.Source != frame) throw new Exception("Still showing placeholder");
            });
            list.SelectedIndex = 0;
            video.Image = thumbnail;
            check("tray settings update auto-hang and pin immediately", () => {
                var auto = Controls<CheckBox>().Single(c => Equals(c.Content, "自动挂上新截图"));
                var pin = ActionButton("钉在桌面");
                var before = app.Settings.AutoHang;
                try {
                    app.Settings.AutoHang = !before; app.SaveSettings();
                    if (auto.IsChecked != !before || !pin.IsEnabled) throw new Exception("Auto-hang or pin stale");
                    app.SetGameDoNotDisturb(true);
                    if (pin.IsEnabled) throw new Exception("Pin available during DND");
                } finally {
                    app.Settings.AutoHang = before; app.SetGameDoNotDisturb(false); app.SaveSettings();
                }
                if (auto.IsChecked != before || !pin.IsEnabled) throw new Exception("Settings not restored");
            });
            list.UnselectAll();
            basket.ShowActivated = false; basket.ShowInTaskbar = false; basket.Opacity = 0;
            Theme.Select("linen"); basket.Show();
            foreach (var theme in new[] { "linen", "color-play" }) {
                Theme.Select(theme);
                basket.UpdateLayout();
                var viewer = Descendants(list).OfType<ScrollViewer>().First();
                viewer.ScrollToVerticalOffset(1850);
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                var offset = viewer.VerticalOffset;
                var rows = list.ItemsSource;
                var panel = Descendants(list).OfType<VirtualizingTilePanel>().Single();
                var first = Descendants(list).OfType<ListBoxItem>().Select(list.ItemContainerGenerator.IndexFromContainer).Min() + 4;
                list.SelectedItems.Add(list.Items[first]); list.SelectedItems.Add(list.Items[first + 1]);
                int changes = 0;
                void Count(Photo? _) => changes++;
                store.Changed += Count;
                foreach (var action in new[] { "挂上绳子", "取下所选" }) {
                    changes = 0;
                    var button = ActionButton(action);
                    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    check($"{theme} {action} keeps scroll, selection and bounded realization", () => {
                        if (changes != 1 || store.Items.Count != (action == "挂上绳子" ? 2 : 0) || list.SelectedItems.Count != 2 || list.ItemsSource != rows)
                            throw new Exception($"Changes={changes}, mounted={store.Items.Count}, selected={list.SelectedItems.Count}");
                        if (offset < 1000 || Math.Abs(viewer.VerticalOffset - offset) > 1 || panel.RealizedCount is < 1 or > 30)
                            throw new Exception($"Scroll {offset} -> {viewer.VerticalOffset}, realized={panel.RealizedCount}");
                    });
                }
                store.Changed -= Count;
                list.UnselectAll();
                store.Trash(store.Collection[1], emitCue: false);
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                check($"{theme} membership change preserves offset", () => {
                    if (Math.Abs(viewer.VerticalOffset - offset) > 1) throw new Exception("Jumped after removal");
                });
            }
            basket.PendingFilter.IsChecked = true;
            basket.SearchBox.Text = "gallery-8";
            var sequence = basket.CurrentRowPhotos();
            var preview = new PreviewWindow(app, sequence[0], sequence) { ShowActivated = false, ShowInTaskbar = false, Opacity = 0 };
            preview.Show();
            try {
                void KeyPress(Key key) => preview.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,
                    PresentationSource.FromVisual(preview), Environment.TickCount, key) { RoutedEvent = Keyboard.KeyDownEvent });
                Image Picture() => Descendants((DependencyObject)preview.Content).OfType<Image>().Single();
                check("pending snapshot follows basket order in both directions", () => {
                    KeyPress(Key.Right);
                    if (!preview.Title.StartsWith(Path.GetFileName(sequence[1].Path))) throw new Exception("Wrong next");
                    KeyPress(Key.Left);
                    if (!preview.Title.StartsWith(Path.GetFileName(sequence[0].Path))) throw new Exception("Wrong previous");
                });
                var updated = BitmapSource.Create(73, 41, 96, 96, PixelFormats.Bgra32, null, new byte[73 * 41 * 4], 73 * 4);
                MediaTools.SavePng(updated, sequence[0].Path);
                await store.Reload(sequence[0]);
                for (int i = 0; i < 100 && (Picture().Source as BitmapSource)?.PixelWidth != 73; i++) await Task.Delay(20);
                check("reload replaces preview with edited full-resolution bitmap", () => {
                    if (Picture().Source is not BitmapSource { PixelWidth: 73, PixelHeight: 41 }) throw new Exception("Stale preview");
                });
                var confirm = app.Settings.ConfirmBeforeDelete;
                var changes = 0;
                var writes = store.PersistCount;
                store.Changed += _ => changes++;
                try {
                    app.Settings.ConfirmBeforeDelete = false;
                    var deleted = app.DeletePhotos(sequence.Take(2), basket);
                    check("basket deletion commits once for multiple photos", () => {
                        if (deleted != 2 || changes != 1 || store.PersistCount != writes + 1)
                            throw new Exception($"Deleted={deleted}, changes={changes}, writes={store.PersistCount - writes}");
                    });
                } finally { app.Settings.ConfirmBeforeDelete = confirm; }
                check("preview skips deleted neighbors", () => {
                    if (!preview.Title.StartsWith(Path.GetFileName(sequence[2].Path))) throw new Exception("Wrong survivor");
                });
            } finally { preview.Close(); }
        } finally {
            basket.Close();
            property.SetValue(app, original);
            Theme.Select(originalTheme);
            original.Persist();
        }
    }
    static async Task CheckCopyFeedback(App app, Action<string, Action> check)
    {
        var original = app.Store;
        var property = typeof(App).GetProperty(nameof(App.Store))!;
        bool current = false, failWrite = false, failFlush = false;
        var published = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var persist = new TaskCompletionSource();
        var writer = new ClipboardWriter(_ => { if (failWrite) throw new IOException(); }, () => { if (failFlush) throw new IOException(); },
            _ => current, (_, _) => persist.Task);
        var store = new Store(app.Settings, writer);
        store.Collection.AddRange(original.Collection);
        property.SetValue(app, store);
        var basket = new BasketWindow(app);
        try {
            var list = basket.MediaList;
            list.SelectedIndex = 0;
            var first = Path.GetFileName(store.Collection.Last().Path);
            var second = Path.GetFileName(store.Collection.First().Path);
            var controls = Descendants((DependencyObject)basket.Content).ToArray();
            var details = controls.OfType<TextBlock>().Single(t => t.Text.StartsWith(first + "\n"));
            var button = controls.OfType<Button>().Single(b => Equals(b.Content, "复制"));
            void Expect(string prefix, bool enabled = true) {
                if (!details.Text.StartsWith(prefix) || button.IsEnabled != enabled)
                    throw new Exception($"Expected {prefix}, got {details.Text}, enabled={button.IsEnabled}");
            }
            var cancelled = basket.CopyCurrent();
            check("basket immediately reports pending copy", () => Expect("正在复制…", false));
            var replacement = store.Copy(new Photo { Path = "replacement.mp4" });
            await cancelled; await replacement;
            check("basket cancellation restores photo details without success", () => Expect(first));
            await basket.CopyCurrent();
            check("basket external takeover does not claim success", () => Expect("剪贴板已被其他应用更新，请重试"));

            var sequence = basket.CurrentRowPhotos();
            var preview = new PreviewWindow(app, sequence[0], sequence);
            try {
                var status = Descendants((DependencyObject)preview.Content).OfType<TextBlock>().Single(t => t.Text.Contains("Ctrl+C 复制"));
                await preview.CopyCurrent();
                check("preview reports superseded clipboard", () => {
                    if (!status.Text.Contains("剪贴板已被其他应用更新")) throw new Exception(status.Text);
                });
                var copyingPreview = preview.CopyCurrent();
                Descendants((DependencyObject)preview.Content).OfType<Button>().Single(b => Equals(b.ToolTip, "下一项"))
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await copyingPreview;
                check("preview ignores copy completion after navigation", () => {
                    if (!status.Text.Contains("Ctrl+C 复制")) throw new Exception(status.Text);
                });
            } finally { preview.Close(); }

            current = true;
            store.Copied += _ => published.TrySetResult();
            var copying = basket.CopyCurrent();
            await published.Task.WaitAsync(TimeSpan.FromSeconds(5));
            check("basket reports publication before persistence", () => {
                if (copying.IsCompleted) throw new Exception("Persistence gate skipped");
                Expect("已复制", false);
            });
            list.SelectedIndex = 1;
            persist.SetResult();
            await copying;
            check("basket completion cannot overwrite a different photo", () => Expect(second));
            var switching = basket.CopyCurrent();
            list.SelectedIndex = 0;
            await switching;
            check("basket publication after switching preserves current photo", () => Expect(first));
            var multiple = basket.CopyCurrent();
            list.SelectAll();
            await multiple;
            check("basket publication cannot overwrite multiple selection", () => Expect("选择一项", false));
            list.UnselectAll(); list.SelectedIndex = 0;
            await basket.CopyCurrent();
            check("basket keeps success after persistence", () => Expect("已复制"));
            failWrite = true;
            await basket.CopyCurrent();
            check("basket reports failure before publication", () => Expect("复制失败，请重试"));
            failWrite = false;
            failFlush = true;
            await basket.CopyCurrent();
            check("basket distinguishes persistence failure after publication", () => Expect("已复制 · 请保持晾图运行以完成粘贴"));
        } finally {
            persist.TrySetResult();
            basket.Close();
            property.SetValue(app, original);
        }
    }
    static IEnumerable<DependencyObject> Descendants(DependencyObject? root) {
        if (root == null) yield break;
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) foreach (var child in Descendants(VisualTreeHelper.GetChild(root, i))) yield return child;
    }
    static void Render(Window window, string name, double width, double height) {
        var root = (FrameworkElement)window.Content; root.Measure(new Size(width, height)); root.Arrange(new Rect(0, 0, width, height)); root.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth), (int)Math.Ceiling(root.ActualHeight), 96, 96, PixelFormats.Pbgra32); bitmap.Render(root); MediaTools.SavePng(bitmap, Path.Combine(Settings.Root, name));
    }
    static void CreateSample(string path) {
        var visual = new DrawingVisual(); using (var dc = visual.RenderOpen()) {
            dc.DrawRectangle(Theme.Brush("#EEF1F5"), null, new Rect(0, 0, 900, 560));
            dc.DrawRoundedRectangle(Brushes.White, null, new Rect(50, 44, 800, 472), 14, 14);
            dc.DrawRectangle(Theme.Brush("#30455F"), null, new Rect(50, 44, 800, 64));
            var text = new FormattedText("项目参考 / 工作台", System.Globalization.CultureInfo.GetCultureInfo("zh-CN"), FlowDirection.LeftToRight, new Typeface("Microsoft YaHei UI"), 24, Brushes.White, 1); dc.DrawText(text, new Point(76, 62));
            for (int i = 0; i < 3; i++) { dc.DrawRoundedRectangle(Theme.Brush("#E4EAF2"), null, new Rect(78 + i * 252, 150, 230, 170), 6, 6); dc.DrawRectangle(Theme.Brush("#C5D2E3"), null, new Rect(78 + i * 252, 340, 172, 12)); }
            dc.DrawRoundedRectangle(Theme.Brush("#4779C7"), null, new Rect(78, 418, 150, 42), 5, 5);
        }
        var bmp = new RenderTargetBitmap(900, 560, 96, 96, PixelFormats.Pbgra32); bmp.Render(visual); MediaTools.SavePng(bmp, path);
    }
}
