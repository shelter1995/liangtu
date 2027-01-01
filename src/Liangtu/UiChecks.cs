using System.Runtime.InteropServices;
using PixelRect = System.Drawing.Rectangle;
namespace Liangtu;

internal static class UiChecks
{
    internal static BitmapSource SampleImage()
    {
        var fixture = new DrawingVisual();
        using (var dc = fixture.RenderOpen()) {
            dc.DrawRectangle(Theme.Brush("#F0F2F7"), null, new Rect(0, 0, 960, 600));
            dc.DrawRectangle(Theme.Brush("#252A34"), null, new Rect(0, 0, 960, 64));
            void Text(string value, double x, double y, double size, Brush ink) => dc.DrawText(new FormattedText(value, System.Globalization.CultureInfo.GetCultureInfo("zh-CN"), FlowDirection.LeftToRight, new Typeface(Theme.Font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), size, ink, 1), new Point(x, y));
            Text("山野手记", 36, 18, 20, Brushes.White);
            Text("一次短暂的出发", 50, 110, 42, Theme.Brush("#293141"));
            Text("把沿途的风景，留在手边。", 52, 178, 18, Theme.Brush("#657085"));
            dc.DrawRoundedRectangle(Theme.Brush("#D8DEE9"), null, new Rect(50, 240, 860, 300), 10, 10);
            dc.DrawEllipse(Theme.Brush("#EFF3FC"), null, new Point(750, 315), 34, 34);
            dc.DrawGeometry(Theme.Brush("#A3B2CD"), null, Geometry.Parse("M50,540 L50,460 L300,280 L540,500 L690,380 L910,510 L910,540 Z"));
            dc.DrawGeometry(Theme.Brush("#667DA5"), null, Geometry.Parse("M50,540 L310,410 L470,510 L780,390 L910,480 L910,540 Z"));
            Text("界面预览用示例图片", 52, 560, 13, Theme.Brush("#657085"));
        }
        var bitmap = new RenderTargetBitmap(960, 600, 96, 96, PixelFormats.Pbgra32); bitmap.Render(fixture); bitmap.Freeze();
        return bitmap;
    }

    public static void Run(App app, Action<string, Action> test)
    {
        var output = Path.Combine(Settings.Root, "ui"); Directory.CreateDirectory(output);
        test("native menu retains Unicode, checked and disabled commands", () => {
            var model = new ContextMenu();
            model.Items.Add(new MenuItem { Header = "系统截图", IsCheckable = true, IsChecked = true });
            model.Items.Add(new MenuItem { Header = "不可用", IsEnabled = false });
            var commands = new Dictionary<uint, MenuItem>();
            var handle = NativeMenu.Build(model.Items, commands);
            try {
                var text = new System.Text.StringBuilder(100); GetMenuString(handle, 0, text, 100, 0x400);
                if (text.ToString() != "系统截图" || (GetMenuState(handle, 0, 0x400) & 8) == 0 || (GetMenuState(handle, 1, 0x400) & 3) == 0) throw new Exception("Native menu state lost");
            } finally { NativeMenu.DestroyMenu(handle); }
        });
        var bitmap = SampleImage();
        var path = Path.Combine(output, "sample.png"); MediaTools.SavePng(bitmap, path);
        var photo = new Photo { Path = path, Image = bitmap };
        const System.Reflection.BindingFlags fields = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        test("card keeps its shadow across hover and press transitions", () => {
            var card = new Card(photo, app);
            var frame = (Border)((Grid)card.Children[0]).Children[0];
            var shadow = frame.Effect as System.Windows.Media.Effects.DropShadowEffect ?? throw new Exception("Missing card shadow");
            var pressed = typeof(Card).GetField("pressed", fields)!;
            for (int i = 0; i < 3; i++) {
                card.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = Mouse.MouseEnterEvent });
                if (frame.Effect != shadow || shadow.BlurRadius != 12 || shadow.ShadowDepth != 5) throw new Exception("Hover replaced or lost the shadow");
                // Exercise the pressed state without capturing the desktop mouse.
                pressed.SetValue(card, true);
                typeof(Card).GetMethod("VisualState", fields)!.Invoke(card, null);
                if (frame.Effect != shadow) throw new Exception("Press replaced the shadow");
                card.CancelInput();
                card.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = Mouse.MouseLeaveEvent });
                if (frame.Effect != shadow || shadow.BlurRadius != 8 || shadow.ShadowDepth != 3 || shadow.Opacity != Theme.Current.ShadowOpacity)
                    throw new Exception("Resting shadow was not restored");
            }
        });
        test("long press stops the gesture timer before dispatching edit", () => {
            var fired = new TaskCompletionSource<GestureAction>();
            DispatcherTimer? timer = null;
            bool runningAtDispatch = true;
            using var gesture = new GestureScheduler(action => {
                runningAtDispatch = timer!.IsEnabled;
                fired.TrySetResult(action);
            }, () => .46);
            timer = (DispatcherTimer)typeof(GestureScheduler).GetField("timer", fields)!.GetValue(gesture)!;
            gesture.Down(0);
            if (!timer.IsEnabled) throw new Exception("Long press was not scheduled");
            RunOnDispatcher(fired.Task);
            if (fired.Task.Result != GestureAction.Edit || runningAtDispatch || timer.IsEnabled || gesture.Up(.5, .5) != GestureAction.None)
                throw new Exception("Long press did not consume the press and stop the timer");
            if (gesture.Down(1, 2) != GestureAction.Open || timer.IsEnabled) throw new Exception("Double click started a timer");
            gesture.Down(2);
            if (gesture.Move(6) != GestureAction.Drag || timer.IsEnabled) throw new Exception("Drag left a timer running");
        });
        test("editor object menu builds native commands with current selection and paste state", () => {
            var editor = new EditorWindow(app, photo);
            try {
                foreach (var name in new[] { "canvas", "selectionLayer" })
                    if (((Canvas)typeof(EditorWindow).GetField(name, fields)!.GetValue(editor)!).ContextMenu != null)
                        throw new Exception("WPF context menu still attached to " + name);
                void Expect(bool selected, bool paste, bool text) {
                    var labels = new[] { "复制标注\tCtrl+C", "粘贴标注\tCtrl+V", "重复标注\tCtrl+D", "删除标注\tDelete", "编辑文字\t双击" };
                    var enabled = new[] { selected, paste, selected, selected, text };
                    var commands = new Dictionary<uint, MenuItem>();
                    var menu = NativeMenu.Build(editor.CreateObjectMenu().Items, commands);
                    try {
                        if (commands.Count != labels.Length) throw new Exception("Wrong editor command count");
                        for (int i = 0; i < labels.Length; i++) {
                            var label = new System.Text.StringBuilder(100);
                            GetMenuString(menu, (uint)i, label, label.Capacity, 0x400);
                            if (label.ToString() != labels[i] || ((GetMenuState(menu, (uint)i, 0x400) & 3) == 0) != enabled[i])
                                throw new Exception("Wrong native command label or state: " + labels[i]);
                        }
                    } finally { NativeMenu.DestroyMenu(menu); }
                }
                Expect(false, false, false);
                editor.SelectTool("矩形"); editor.BeginStroke(new Point(40, 50)); editor.EndStroke(new Point(150, 180));
                Expect(true, false, false);
                editor.CopySelection(); editor.DeleteSelection();
                Expect(false, true, false);
                editor.SelectTool("文字"); editor.BeginStroke(new Point(200, 100));
                Expect(true, true, true);
            } finally { editor.CloseWithoutPrompt(); }
        });
        test("portrait corner actions clear the peg at all shelf scales", () => {
            var card = new Card(new Photo { Path = path, Image = new CroppedBitmap(bitmap, new Int32Rect(0, 0, 40, 400)) }, app);
            var group = (Grid)card.Children[0];
            Rect Bounds(int index) {
                var element = group.Children[index];
                return element.TransformToAncestor(group).TransformBounds(new Rect(element.RenderSize));
            }
            foreach (var scale in new[] { .5, .8, 1, 1.35 }) {
                card.Resize(scale);
                card.Measure(new Size(250, 300)); card.Arrange(new Rect(0, 0, 250, 300));
                var peg = Bounds(1); var left = Bounds(2); var right = Bounds(3);
                if (left.Width != 24 || right.Width != 24 || left.Right > peg.Left - 2 || right.Left < peg.Right + 2 ||
                    Math.Abs(peg.Left - left.Right - (right.Left - peg.Right)) > .01)
                    throw new Exception($"scale={scale}, peg={peg}, corners={left}, {right}");
            }
        });
        test("photo menus isolate pin, basket and unmounted side actions", () => {
            var other = new Photo { Path = "other.png", Image = bitmap };
            var original = app.Settings.GameDoNotDisturb;
            var owner = new PinnedImageWindow(app, photo);
            MenuItem? Find(ContextMenu menu, string label) => menu.Items.OfType<MenuItem>().SingleOrDefault(i => Equals(i.Header, Localization.FromChinese(label)));
            app.Store.Items.Add(other);
            try {
                var pin = app.PhotoMenu(photo, PhotoMenuContext.Pinned, owner);
                if (Find(pin, "钉在桌面") != null || Find(pin, "取下左侧全部") != null || Find(pin, "取下右侧全部") != null ||
                    Find(pin, "挂回晾衣绳") == null || Find(pin, "放入篮子（不挂回）") == null) throw new Exception("Pin actions");
                var line = app.PhotoMenu(photo);
                if (Find(line, "取下右侧全部")?.IsEnabled != false || Find(line, "取下左侧全部")?.IsEnabled != false) throw new Exception("Missing index");
                app.Settings.GameDoNotDisturb = true;
                var basket = app.PhotoMenu(photo, PhotoMenuContext.Basket);
                if (Find(basket, "取下左侧全部") != null || Find(basket, "取下右侧全部") != null ||
                    Find(basket, "挂回晾衣绳") == null || Find(basket, "钉在桌面")?.IsEnabled != false) throw new Exception("Basket actions");
                app.Settings.GameDoNotDisturb = false;
                basket = app.PhotoMenu(other, PhotoMenuContext.Basket);
                if (Find(basket, "取下放篮子") == null || Find(basket, "挂回晾衣绳") != null || Find(basket, "钉在桌面")?.IsEnabled != true)
                    throw new Exception("Mounted basket actions");
            } finally { app.Store.Items.Remove(other); app.Settings.GameDoNotDisturb = original; owner.CloseWithoutReturn(); }
        });
        test("watched roots and duplicate folder labels stay distinct in both submenus", () => {
            var original = app.Settings.ExtraFolders;
            try {
                app.Settings.ExtraFolders = new() { @"D:\", @"D:\one\shots\", @"E:\two\Shots" };
                var menu = app.CreateTrayMenu().Items.OfType<MenuItem>().Single(i => Equals(i.Header, Localization.FromChinese("同时监视文件夹")));
                var stop = menu.Items.OfType<MenuItem>().Single(i => i.HasItems);
                foreach (var list in new[] { menu, stop })
                    if (!list.Items.OfType<MenuItem>().Take(3).Select(i => i.Header.ToString()).SequenceEqual(app.Settings.ExtraFolders))
                        throw new Exception("Ambiguous folder labels");
            } finally { app.Settings.ExtraFolders = original; }
        });
        test("pin zoom stays centered and clamped in physical pixels across mixed DPI desktops", () => {
            var chrome = new Size(20, 80);
            foreach (var (primary, dpi, side) in new[] { (1.5, 1.0, "right"), (1.0, 1.5, "left"), (2.0, 1.25, "above") }) {
                var primaryWidth = (int)(1920 * primary);
                var (left, top) = side switch { "right" => (primaryWidth, -240), "left" => (-2400, 100), _ => (primaryWidth - 2400, -1500) };
                var area = new PixelRect(left, top, 2400, 1400);
                int Px(double dip) => (int)Math.Round(dip * dpi);
                var current = new PixelRect(left + 600, top + 400, Px(620), Px(380));
                var zoom = PinnedImageWindow.ZoomBounds(current, area, dpi, chrome, 2, 1.2);
                if (zoom.Width != Px(740) || zoom.Height != Px(440) ||
                    Math.Abs(2 * (zoom.X - current.X) + zoom.Width - current.Width) > 1 ||
                    Math.Abs(2 * (zoom.Y - current.Y) + zoom.Height - current.Height) > 1)
                    throw new Exception($"Center or size shifted at {primary} -> {dpi}: {zoom}");
                current.Offset(1300, 750);
                zoom = PinnedImageWindow.ZoomBounds(current, area, dpi, chrome, 2, 10);
                if (!area.Contains(zoom) || zoom.Right != area.Right || zoom.Bottom != area.Bottom)
                    throw new Exception($"Zoom escaped {area} at {primary} -> {dpi}: {zoom}");
                var portrait = new PixelRect(left, top, Px(280), Px(480));
                zoom = PinnedImageWindow.ZoomBounds(portrait, area, dpi, chrome, .1, 1.5);
                if (zoom.Height != Px(680) || zoom.Left != left || zoom.Top != top) throw new Exception("Portrait zoom used toolbar width");
            }
        });
        test("already hidden shelf completes capture wait synchronously", () => {
            if (!app.Line.WaitForHiddenAsync(TimeSpan.Zero).IsCompletedSuccessfully) throw new Exception("Hidden wait was deferred");
        });
        test("card drag requests DROPEFFECT_COPY", () => {
            var effect = (MemoryStream)Card.DragData(photo).GetData("Preferred DropEffect", false);
            if (BitConverter.ToInt32(effect.ToArray(), 0) != 1) throw new Exception("Drag should prefer copy");
        });
        test("cancelled card feedback never fades out a success label", () => {
            var card = new Card(photo, app);
            card.SetCopying(); card.SetCopied(false);
            var feedback = ((Grid)card.Children[0]).Children.OfType<Border>().Last();
            if (card.Busy || ((TextBlock)feedback.Child).Text.Contains(Localization.Text("Copied"))) throw new Exception("False success");
        });
        test("pin distinguishes cancellation, external takeover, publication and persistence failure", () =>
            RunOnDispatcher(CheckPinnedCopy(app, photo)));
        test("tray ignores middle click and left click retracts once", () => {
            var previous = app.Line;
            var line = new LineWindow(app);
            var property = typeof(App).GetProperty(nameof(App.Line))!;
            property.SetValue(app, line);
            try {
                // Exercise the retract branch without showing a desktop window.
                typeof(LineWindow).GetProperty(nameof(LineWindow.Revealed))!.SetValue(line, true);
                app.HandleTrayMouseClick(System.Windows.Forms.MouseButtons.Middle);
                if (!line.Revealed) throw new Exception("Middle click toggled the line");
                app.HandleTrayMouseClick(System.Windows.Forms.MouseButtons.Left);
                if (line.Revealed || line.IsVisible) throw new Exception("Left click did not retract");
            } finally { line.Close(); property.SetValue(app, previous); }
        });
        test("welcome dismissal stays pending and only Start saves the screenshot choice", () => {
            var original = app.Settings;
            var root = Settings.Root;
            var property = typeof(App).GetProperty(nameof(App.Settings))!;
            // Suppress the post-confirmation reveal in this windowless suite.
            property.SetValue(app, new Settings { GameDoNotDisturb = true });
            Settings.Root = Path.Combine(output, "welcome-settings");
            try {
                app.Settings.Save();
                var dismissed = app.CreateWelcomeDialog();
                var check = ((Panel)dismissed.Content).Children.OfType<CheckBox>().Single();
                if (check.IsChecked != true || dismissed.IsVisible) throw new Exception("First-run default");
                dismissed.Close();
                if (app.Settings.Welcomed || app.Settings.HandleScreenshots || Settings.Load().Welcomed) throw new Exception("Dismissal committed settings");
                foreach (bool enabled in new[] { true, false }) {
                    var dialog = app.CreateWelcomeDialog();
                    var controls = ((Panel)dialog.Content).Children;
                    var start = controls.OfType<Button>().Single();
                    if (!start.IsDefault) throw new Exception("Start must be the default action");
                    controls.OfType<CheckBox>().Single().IsChecked = enabled;
                    start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    var saved = Settings.Load();
                    if (!saved.Welcomed || saved.HandleScreenshots != enabled || !app.Settings.Welcomed || app.Settings.HandleScreenshots != enabled)
                        throw new Exception("Start did not save the choice");
                    var reopened = app.CreateWelcomeDialog();
                    if (((Panel)reopened.Content).Children.OfType<CheckBox>().Single().IsChecked != enabled) throw new Exception("Reopened with wrong setting");
                    reopened.Close();
                }
            } finally { Settings.Root = root; property.SetValue(app, original); }
        });
        test("successful copy feedback is immediately fully visible", () => {
            var card = new Card(photo, app); card.SetCopied(true);
            var group = (Grid)card.Children[0]; var feedback = (Border)group.Children[group.Children.Count - 1];
            if (feedback.Opacity != 1) throw new Exception("Copy success still waits for a fade-in");
        });
        test("copying feedback is immediate and never claims premature success", () => {
            var card = new Card(photo, app); card.SetCopying();
            var group = (Grid)card.Children[0]; var feedback = (Border)group.Children[group.Children.Count - 1];
            if (feedback.Opacity != 1 || ((TextBlock)feedback.Child).Text != "正在复制…" || !card.Busy) throw new Exception("Missing honest pending feedback");
            card.SetCopied(true);
            if (card.Busy || ((TextBlock)feedback.Child).Text != "✓  " + Localization.Text("Copied")) throw new Exception("Pending state survived successful publication");
        });
        test("card corner hit target works across sibling visuals and transforms", () => {
            var originalScale = app.Settings.Scale;
            try {
                foreach (var size in new[] { .8, 1.0, 1.35 }) {
                    app.Settings.Scale = size;
                    var card = new Card(photo, app);
                    var group = (Grid)card.Children[0];
                    var frame = (Border)group.Children[0];
                    var cross = (Border)group.Children[2];
                    foreach (var tilt in new[] { -8.0, 0, 8.0 }) {
                        group.RenderTransform = new RotateTransform(tilt, 125, 0);
                        frame.RenderTransform = new ScaleTransform(1.035, 1.035);
                        cross.RenderTransform = new ScaleTransform(.8, .8);
                        card.Measure(new Size(250, 300)); card.Arrange(new Rect(0, 0, 250, 300));
                        var radius = cross.ActualWidth / 2;
                        var center = cross.TranslatePoint(new Point(radius, radius), frame);
                        if (!HitSurface.Contains(cross, frame, center, radius))
                            throw new Exception($"Corner center missed at size={size}, tilt={tilt}");
                        foreach (var local in new[] { new Point(0, 0), new Point(cross.ActualWidth + 1, radius) }) {
                            if (HitSurface.Contains(cross, frame, cross.TranslatePoint(local, frame), radius))
                                throw new Exception("Outside/circular corner incorrectly accepted");
                        }
                        if (!HitSurface.Contains(frame, card, frame.TranslatePoint(new Point(frame.Width / 2, frame.Height / 2), card), 16))
                            throw new Exception("Existing ancestor hit testing regressed");
                    }
                }
            } finally { app.Settings.Scale = originalScale; }
        });
        EditorChecks.RunUi(app, photo, test);
        TextChecks.Run(app, photo, test);
        test("editor and dialogs render without showing windows or injecting input", () => {
            Render(new EditorWindow(app, photo), "editor", 1120, 740);
            Render(new EditorWindow(app, photo), "editor-compact", 760, 460);
            var about = app.CreateAboutDialog();
            var actions = ((Panel)about.Content).Children.OfType<StackPanel>().Last();
            if (!actions.Children.OfType<Button>().Any(b => Equals(b.Content, "新手引导"))) throw new Exception("Missing onboarding action");
            Render(about, "about", 480, 440);
            Render(app.CreateWelcomeDialog(), "welcome", 500, 580);
            Render(app.CreateShortcutDialog(true), "shortcut", 500, 360);
        });
        void Render(Window window, string name, int width, int height) {
            var content = (FrameworkElement)window.Content;
            window.Content = null;
            var wrapper = new Border { Background = window.Background, Child = content, Resources = window.Resources, UseLayoutRounding = true, SnapsToDevicePixels = true };
            System.Windows.Documents.TextElement.SetFontFamily(wrapper, window.FontFamily);
            System.Windows.Documents.TextElement.SetFontSize(wrapper, window.FontSize);
            System.Windows.Documents.TextElement.SetForeground(wrapper, window.Foreground);
            TextOptions.SetTextFormattingMode(wrapper, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(wrapper, TextRenderingMode.ClearType);
            wrapper.Measure(new Size(width, height)); wrapper.Arrange(new Rect(0, 0, width, height)); wrapper.UpdateLayout();
            var bounds = new List<string>();
            void Inspect(DependencyObject node) {
                if (node is Button button) { var rect = button.TransformToAncestor(wrapper).TransformBounds(new Rect(button.RenderSize)); bounds.Add($"{button.ToolTip ?? button.Content}: {rect}"); }
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) Inspect(VisualTreeHelper.GetChild(node, i));
            }
            Inspect(wrapper); File.WriteAllLines(Path.Combine(output, name + "-layout.txt"), bounds);
            var result = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); result.Render(wrapper);
            MediaTools.SavePng(result, Path.Combine(output, name + ".png")); window.Close();
        }
    }
    // Run in the visible-window harness only. Exercise the real dispatcher and
    // capture window without reading the desktop or publishing a screenshot.
    internal static async Task CheckCapture(App app, BitmapSource image, Action<string, Action> test)
    {
        var line = app.Line;
        var factory = app.CreateCaptureWindow;
        var area = line.Screen.WorkingArea;
        var bounds = new PixelRect(area.Left, area.Top, 400, 160);
        var sample = new CroppedBitmap(image, new Int32Rect(0, 0, bounds.Width, bounds.Height));
        int created = 0;
        bool premature = false;
        var loaded = new TaskCompletionSource<CaptureWindow>(TaskCreationOptions.RunContinuationsAsynchronously);
        app.CreateCaptureWindow = done => {
            ++created;
            premature |= line.IsVisible || line.Revealed || line.Busy;
            var window = new CaptureWindow(done, sample, bounds);
            window.Loaded += (_, _) => loaded.TrySetResult(window);
            return window;
        };
        try {
            line.Reveal(true, 5);
            line.Busy = true;
            app.Capture(); app.Capture();
            var hidden = line.WaitForHiddenAsync(TimeSpan.FromSeconds(2));
            await Task.Delay(360);
            test("capture waits through a busy shelf beyond the former delay", () => {
                if (created != 0 || hidden.IsCompleted || !line.IsVisible) throw new Exception("Early capture or hide signal");
            });
            line.Busy = false;
            line.Retract();
            test("retraction does not complete the hidden signal at animation start", () => {
                if (line.IsVisible && hidden.IsCompleted) throw new Exception("Still visible");
            });
            await hidden;
            var capture = await loaded.Task.WaitAsync(TimeSpan.FromSeconds(2));
            app.Capture();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            test("repeated capture reuses one overlay after the shelf hides", () => {
                if (premature || created != 1 || !capture.IsVisible || app.Windows.OfType<CaptureWindow>().Single() != capture)
                    throw new Exception($"premature={premature}, created={created}");
            });
            capture.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Right) { RoutedEvent = Mouse.MouseDownEvent });
            test("right click closes capture without publishing", () => {
                if (capture.IsVisible || app.PendingCaptureCount != 0) throw new Exception("Capture not cancelled");
            });
            loaded = new(TaskCreationOptions.RunContinuationsAsynchronously);
            app.Capture();
            var next = await loaded.Task.WaitAsync(TimeSpan.FromSeconds(2));
            test("closed capture releases the single instance", () => {
                if (created != 2 || next == capture) throw new Exception("Closed overlay retained");
            });
        } finally {
            line.Busy = false;
            app.CreateCaptureWindow = factory;
            foreach (var window in app.Windows.OfType<CaptureWindow>().ToArray()) window.Close();
        }
    }
    static void RunOnDispatcher(Task task)
    {
        var frame = new DispatcherFrame();
        var pending = task.WaitAsync(TimeSpan.FromSeconds(10));
        pending.GetAwaiter().OnCompleted(() => frame.Continue = false);
        Dispatcher.PushFrame(frame);
        pending.GetAwaiter().GetResult();
    }
    static async Task CheckPinnedCopy(App app, Photo photo)
    {
        var original = app.Store;
        var property = typeof(App).GetProperty(nameof(App.Store))!;
        bool current = false, failWrite = false, failFlush = false;
        var persistence = new TaskCompletionSource();
        var published = new TaskCompletionSource();
        var writer = new ClipboardWriter(_ => { if (failWrite) throw new IOException(); },
            () => { if (failFlush) throw new IOException(); }, _ => current, (_, _) => persistence.Task);
        var store = new Store(app.Settings, writer);
        property.SetValue(app, store);
        var pin = new PinnedImageWindow(app, photo);
        try {
            var feedback = ((DockPanel)((Border)pin.Content).Child).Children.OfType<TextBlock>().Single();
            var initial = feedback.Text;
            var cancelled = pin.Copy();
            if (feedback.Text != "正在复制…") throw new Exception("Missing pending feedback");
            var replacement = store.Copy(new Photo { Path = "replacement.mp4" });
            await cancelled; await replacement;
            if (feedback.Text != initial || initial.Contains("已复制")) throw new Exception("False success on cancellation");
            var stale = pin.Copy();
            var latest = pin.Copy();
            await stale;
            if (feedback.Text != "正在复制…") throw new Exception("Stale request overwrote pending feedback");
            await latest;
            if (feedback.Text != "剪贴板已被其他应用更新，请重试") throw new Exception("External takeover");
            failWrite = true;
            await pin.Copy();
            if (feedback.Text != "复制失败，请重试") throw new Exception("Write failure");
            failWrite = false; current = true;
            store.Copied += _ => published.TrySetResult();
            var copy = pin.Copy();
            await published.Task.WaitAsync(TimeSpan.FromSeconds(5));
            if (copy.IsCompleted || feedback.Text != "已复制 · 滚轮缩放") throw new Exception("Feedback waited for persistence");
            persistence.SetResult();
            await copy;
            if (feedback.Text != "已复制 · 滚轮缩放") throw new Exception("Success lost after persistence");
            failFlush = true;
            await pin.Copy();
            if (feedback.Text != "已复制 · 请保持晾图运行以完成粘贴") throw new Exception("Persistence failure");
        } finally {
            persistence.TrySetResult();
            pin.CloseWithoutReturn();
            property.SetValue(app, original);
        }
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetMenuString(IntPtr menu, uint item, System.Text.StringBuilder value, int maximum, uint flags);
    [DllImport("user32.dll")] static extern uint GetMenuState(IntPtr menu, uint item, uint flags);
}
