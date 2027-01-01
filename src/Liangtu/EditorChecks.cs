using System.Windows.Controls.Primitives;
namespace Liangtu;

internal static class EditorChecks
{
    public static void Run(Action<string, Action> test)
    {
        void Assert(bool ok) { if (!ok) throw new InvalidOperationException("Editor regression"); }
        BitmapSource Bitmap(int w, int h, byte red) {
            var pixels = new byte[w * h * 4]; for (int i = 0; i < pixels.Length; i += 4) { pixels[i + 2] = red; pixels[i + 3] = 255; }
            var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, pixels, w * 4); b.Freeze(); return b;
        }
        test("raster eraser restores only sampled circles including alpha and clipped edges", () => {
            const int w = 320, h = 25;
            var pixels = new byte[w * h * 4];
            for (int i = 0; i < w * h; i++) {
                pixels[i * 4] = (byte)(i % 101);
                pixels[i * 4 + 1] = (byte)(i / w);
                pixels[i * 4 + 3] = (byte)(128 + i % 128);
            }
            var clean = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, pixels, w * 4);
            var eraser = new RasterEraser(Bitmap(w, h, 200), clean);
            eraser.Erase(new(7, 11), new(307, 11), 2);
            eraser.Erase(new(0, 0), new(0, 0), 3);
            var actual = new byte[pixels.Length];
            eraser.Image.CopyPixels(actual, w * 4, 0);
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) {
                int dx = x - Math.Clamp(x, 7, 307), dy = y - 11;
                bool erased = dx * dx + dy * dy <= 4 || x * x + y * y <= 9;
                int offset = (y * w + x) * 4;
                for (int c = 0; c < 4; c++) {
                    int expected = erased ? pixels[offset + c] : c == 3 ? 255 : c == 2 ? 200 : 0;
                    if (actual[offset + c] != expected)
                        throw new Exception($"Pixel ({x},{y}) channel {c} expected {expected}, got {actual[offset + c]}");
                }
            }
        });
        test("editor redo restores cropped image and matching eraser baseline", () => {
            var original = Bitmap(4, 3, 20); var cropped = Bitmap(2, 2, 80); var baseline = Bitmap(2, 2, 20);
            var history = new EditHistory(original); history.Commit(cropped, baseline);
            Assert(history.Undo() && !history.IsDirty && history.CanRedo);
            Assert(history.Redo() && history.Current.Image == cropped && history.Current.Baseline == baseline && history.IsDirty);
        });
        test("editor new edit after undo discards redo branch", () => {
            var b = Bitmap(2, 2, 20); var history = new EditHistory(b);
            history.Commit(Bitmap(2, 2, 30), b); history.Undo(); history.Commit(Bitmap(2, 2, 40), b);
            Assert(!history.CanRedo && !history.Redo());
        });
        test("editor history tracks saved revision through undo and redo", () => {
            var b = Bitmap(2, 2, 20); var history = new EditHistory(b);
            history.Commit(Bitmap(2, 2, 30), b); history.MarkSaved(); history.Undo(); Assert(history.IsDirty);
            Assert(history.Redo() && !history.IsDirty);
        });
        test("editor zoom preserves image pixel under mouse including zoom limits", () => {
            var state = new ImageViewState { ImageSize = new Size(1200, 800), ViewSize = new Size(900, 600) }; state.Fit();
            var mouse = new Point(620, 170); var pixel = state.ToImage(mouse);
            foreach (var scale in new[] { 2.0, .0001, 100.0, .75 }) { state.ZoomAt(scale, mouse); Assert((state.ToImage(mouse) - pixel).Length < .0001); }
            Assert(!state.Fitted);
        });
        test("editor pan and inverse coordinates remain exact at noninteger zoom", () => {
            var state = new ImageViewState { ImageSize = new Size(800, 600), ViewSize = new Size(1000, 700) }; state.Fit(); state.ZoomAt(1.25, new Point(500, 350));
            var before = state.ToView(new Point(120, 90)); state.Pan(new Vector(-37, 82));
            Assert((state.ToView(new Point(120, 90)) - before - new Vector(-37, 82)).Length < .0001);
            Assert((state.ToImage(state.ToView(new Point(20, 40))) - new Point(20, 40)).Length < .0001);
        });
        test("custom annotation colors survive settings reload", () => {
            var settings = new Settings { AnnotationColor = "#123ABC", AnnotationCustomColors = new[] { 0x123ABC, 0xABC123 } }; settings.Save();
            var restored = Settings.Load(); var color = AnnotationColors.Parse(restored.AnnotationColor); var slots = AnnotationColors.Slots(restored.AnnotationCustomColors);
            Assert(color.R == 0x12 && color.G == 0x3A && color.B == 0xBC && slots.Length == 16 && slots[0] == 0x123ABC && slots[15] == 0xFFFFFF);
            Assert(AnnotationColors.Slots(null).Length == 16 && AnnotationColors.Parse("bad").R == 226);
        });
        test("Shift shape constraint produces equal sides in all four drag directions", () => {
            foreach (int dx in new[] { -1, 1 }) foreach (int dy in new[] { -1, 1 }) {
                var anchor = new Point(300, 300); var pointer = anchor + new Vector(dx * 120, dy * 50);
                var rect = ShapeBounds.Calculate(anchor, pointer, new Size(800, 700), true);
                Assert(rect.Width == 120 && rect.Height == 120 && rect.X == (dx < 0 ? 180 : 300) && rect.Y == (dy < 0 ? 180 : 300));
                var free = ShapeBounds.Calculate(anchor, pointer, new Size(800, 700), false); Assert(free.Width == 120 && free.Height == 50);
            }
        });
        test("Shift shape stays square at canvas edges and never reverses outward drag", () => {
            var rect = ShapeBounds.Calculate(new Point(900, 500), new Point(1100, 540), new Size(960, 600), true);
            Assert(rect == new Rect(900, 500, 60, 60));
            rect = ShapeBounds.Calculate(new Point(60, 60), new Point(-100, 40), new Size(960, 600), true);
            Assert(rect == new Rect(0, 0, 60, 60));
            rect = ShapeBounds.Calculate(new Point(0, 100), new Point(-100, 200), new Size(960, 600), true);
            Assert(rect.Width == 0 && rect.Height == 0);
        });
        test("Shift line snaps to all eight horizontal vertical and diagonal directions", () => {
            var anchor = new Point(300, 300); var size = new Size(800, 700);
            foreach (var pair in new[] {
                (new Vector(150, 20), new Vector(150, 0)), (new Vector(100, 70), new Vector(85, 85)),
                (new Vector(20, 150), new Vector(0, 150)), (new Vector(-70, 100), new Vector(-85, 85)),
                (new Vector(-150, 20), new Vector(-150, 0)), (new Vector(-100, -70), new Vector(-85, -85)),
                (new Vector(20, -150), new Vector(0, -150)), (new Vector(100, -70), new Vector(85, -85)) }) {
                Assert((ShapeBounds.LineEnd(anchor, anchor + pair.Item1, size, true) - anchor - pair.Item2).Length < .001);
                Assert(ShapeBounds.LineEnd(anchor, anchor + pair.Item1, size, false) == anchor + pair.Item1);
            }
        });
        test("Shift line clipping preserves angle and zero-length outward drag", () => {
            var size = new Size(960, 600); var anchor = new Point(900, 500);
            Assert(ShapeBounds.LineEnd(anchor, new Point(1100, 630), size, true) == new Point(960, 560));
            Assert(ShapeBounds.LineEnd(anchor, new Point(1100, 520), size, true) == new Point(960, 500));
            Assert(ShapeBounds.LineEnd(anchor, new Point(920, 800), size, true) == new Point(900, 600));
            Assert(ShapeBounds.LineEnd(new Point(0, 100), new Point(-120, 60), size, true) == new Point(0, 100));
        });
    }
    public static void RunUi(App app, Photo photo, Action<string, Action> test)
    {
        byte[] Pixels(BitmapSource bitmap) { var bytes = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4]; new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0).CopyPixels(bytes, bitmap.PixelWidth * 4, 0); return bytes; }
        void Assert(bool value) { if (!value) throw new InvalidOperationException("Editor UI regression"); }
        EditorWindow Create() {
            var editor = new EditorWindow(app, photo); var content = (FrameworkElement)editor.Content;
            content.Measure(new Size(900, 640)); content.Arrange(new Rect(0, 0, 900, 640)); content.UpdateLayout(); return editor;
        }
        Canvas? FindCanvas(DependencyObject node) {
            if (node is Canvas canvas && System.Windows.Automation.AutomationProperties.GetName(canvas) == "图片标注画布") return canvas;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) { var result = FindCanvas(VisualTreeHelper.GetChild(node, i)); if (result != null) return result; }
            return null;
        }
        foreach (var tool in new[] { "直线", "荧光笔" })
        test("text tool selects existing ink and edits color and width in single undo steps: " + tool, () => {
            var editor = Create();
            try {
                var controls = TextChecks.Descendants((DependencyObject)editor.Content).ToArray();
                var slider = controls.OfType<Slider>().Single();
                var font = controls.OfType<ComboBox>().Single(c => Equals(c.ToolTip, "文字字体"));
                var red = controls.OfType<RadioButton>().Single(c => Equals(c.ToolTip, "颜色 #E24D40"));
                var blue = controls.OfType<RadioButton>().Single(c => Equals(c.ToolTip, "颜色 #267BDC"));
                editor.SelectTool(tool); red.IsChecked = true; slider.Value = 5;
                editor.BeginStroke(new(100, 100)); editor.EndStroke(new(300, 100));
                var original = editor.Shapes.Single();
                editor.SelectTool("画笔"); blue.IsChecked = true; slider.Value = 12;
                editor.SelectTool("文字"); editor.BeginStroke(new(180, 100)); editor.EndStroke(new(180, 100));
                Assert(editor.SelectedShape == original.Id && slider.Value == 5 && red.IsChecked == true);
                Assert(((FrameworkElement)slider.Parent).Visibility == Visibility.Visible && ((FrameworkElement)font.Parent).Visibility == Visibility.Collapsed);
                blue.IsChecked = true;
                var colored = editor.Shapes.Single();
                Assert(colored == (original with { Color = AnnotationColors.Parse("#267BDC") }));
                slider.RaiseEvent(new DragStartedEventArgs(0, 0));
                for (int i = 6; i <= 15; i++) {
                    slider.Value = i;
                    Assert(editor.Shapes.Single().Width == i * (tool == "荧光笔" ? 6 : 1));
                }
                slider.RaiseEvent(new DragCompletedEventArgs(0, 0, false));
                editor.Undo(); Assert(editor.Shapes.Single() == colored && slider.Value == 5 && blue.IsChecked == true);
                editor.Undo(); Assert(editor.Shapes.Single() == original && red.IsChecked == true);
                editor.Redo(); Assert(editor.Shapes.Single() == colored && blue.IsChecked == true);
            } finally { editor.CloseWithoutPrompt(); }
        });
        test("undo and redo of image text scaling synchronize font size and selection", () => {
            var editor = Create();
            try {
                IEnumerable<T> Controls<T>() => TextChecks.Descendants((DependencyObject)editor.Content).OfType<T>();
                editor.SelectTool("文字"); editor.BeginStroke(new(100, 100));
                Controls<TextBox>().Single(t => t.AcceptsReturn && !t.IsReadOnly).Text = "缩放文字";
                editor.SelectTool("画笔"); editor.BeginStroke(new(110, 110)); editor.EndStroke(new(110, 110));
                var size = Controls<ComboBox>().Single(c => c.IsEditable);
                var original = editor.Texts.Single();
                var handle = Controls<System.Windows.Shapes.Shape>().Single(s => System.Windows.Automation.AutomationProperties.GetName(s) == "对象手柄 BottomRight");
                var corner = new Point(Canvas.GetLeft(handle) + handle.Width / 2, Canvas.GetTop(handle) + handle.Height / 2);
                editor.BeginStroke(corner); editor.EndStroke(corner + new Vector(60, 0));
                var scaled = editor.Texts.Single();
                Assert(scaled.FontSize > original.FontSize);
                void Check(TextAnnotation expected) {
                    Assert(editor.SelectedText == expected.Id && editor.Texts.Single() == expected);
                    Assert(((FrameworkElement)size.Parent).Visibility == Visibility.Visible && size.Text == expected.FontSize.ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
                editor.Undo(); Check(original);
                editor.Redo(); Check(scaled);
            } finally { editor.CloseWithoutPrompt(); }
        });
        foreach (var tool in new[] { "矩形", "圆形" })
        test("Shift live preview, final commit and undo/redo: " + tool, () => {
            var editor = Create();
            try {
                var original = Pixels(editor.Flatten()); editor.Viewport.SetZoom(2.25); editor.Viewport.Pan(-140, 90);
                editor.SelectTool(tool); editor.BeginStroke(new Point(100, 100)); editor.MoveStroke(new Point(250, 160));
                var canvas = FindCanvas((DependencyObject)editor.Content) ?? throw new Exception("Canvas missing");
                var shape = canvas.Children.OfType<System.Windows.Shapes.Shape>().Single();
                Assert(shape.Width == 150 && shape.Height == 60);
                Assert(editor.UpdateShapeConstraint(true) && shape.Width == 150 && shape.Height == 150);
                Assert(editor.UpdateShapeConstraint(false) && shape.Width == 150 && shape.Height == 60);
                editor.UpdateShapeConstraint(true); var preview = Pixels(editor.Flatten());
                editor.EndStroke(new Point(250, 160), true); Assert(preview.SequenceEqual(Pixels(editor.Flatten())));
                editor.Undo(); Assert(original.SequenceEqual(Pixels(editor.Flatten())));
                editor.BeginStroke(new Point(0, 100)); editor.EndStroke(new Point(-100, 180), true);
                editor.Redo(); Assert(preview.SequenceEqual(Pixels(editor.Flatten())));
                editor.SelectTool("裁剪"); editor.BeginStroke(new Point(20, 20)); editor.MoveStroke(new Point(100, 60), true);
                Assert(!editor.UpdateShapeConstraint(true)); editor.EndStroke(new Point(100, 60), true);
                Assert(editor.PendingCrop == new Rect(20,20,80,40)); editor.ConfirmCrop();
                Assert(editor.Flatten().PixelWidth == 80 && editor.Flatten().PixelHeight == 40);
            } finally { editor.CloseWithoutPrompt(); }
        });
        foreach (var tool in new[] { "直线", "箭头" })
        test("Shift line live toggle, arrowhead alignment and history: " + tool, () => {
            var editor = Create();
            try {
                var original = Pixels(editor.Flatten()); editor.Viewport.SetZoom(2.5); editor.Viewport.Pan(-120, 70);
                editor.SelectTool(tool); editor.BeginStroke(new Point(100, 100)); editor.MoveStroke(new Point(240, 180));
                var path = FindCanvas((DependencyObject)editor.Content)!.Children.OfType<System.Windows.Shapes.Path>().Single();
                Point EndPoint() {
                    var flattened = PathGeometry.CreateFromGeometry(path.Data);
                    if (flattened.Figures.Count == 0) throw new Exception($"Empty flattened geometry: type={path.Data.GetType().Name}, data={path.Data}, bounds={path.Data.Bounds}");
                    var segment = flattened.Figures[0].Segments.Last();
                    return segment switch { LineSegment line => line.Point, PolyLineSegment line => line.Points[^1], _ => throw new Exception("Unexpected line geometry") };
                }
                Assert(EndPoint() == new Point(240, 180));
                Assert(editor.UpdateShapeConstraint(true)); Assert((EndPoint() - new Point(210, 210)).Length < .001);
                if (tool == "箭头") {
                    var head = PathGeometry.CreateFromGeometry(path.Data).Figures[1];
                    var points = head.Segments.SelectMany(segment => segment is PolyLineSegment poly ? poly.Points.AsEnumerable() : new[] { ((LineSegment)segment).Point }).ToArray();
                    Assert((points[0] - EndPoint()).Length < .001);
                    var a = head.StartPoint - EndPoint(); var b = points[^1] - EndPoint();
                    Assert(Math.Abs(a.Length - b.Length) < .001 && Math.Abs((a + b).X - (a + b).Y) < .001);
                }
                editor.UpdateShapeConstraint(false); Assert(EndPoint() == new Point(240, 180));
                editor.UpdateShapeConstraint(true); var preview = Pixels(editor.Flatten());
                editor.EndStroke(new Point(240, 180), true); Assert(preview.SequenceEqual(Pixels(editor.Flatten())));
                editor.Undo(); Assert(original.SequenceEqual(Pixels(editor.Flatten())));
                editor.BeginStroke(new Point(0, 100)); editor.EndStroke(new Point(-120, 60), true);
                editor.Redo(); Assert(preview.SequenceEqual(Pixels(editor.Flatten())));
            } finally { editor.CloseWithoutPrompt(); }
        });
        test("editor zoom/pan never changes saved pixel dimensions or annotation coordinates", () => {
            var editor = Create();
            try {
                var original = editor.Flatten();
                editor.SelectTool("矩形"); editor.BeginStroke(new Point(100, 100)); editor.EndStroke(new Point(300, 200));
                var marked = editor.Flatten(); var expected = Pixels(marked); Assert(!expected.SequenceEqual(Pixels(original)));
                editor.Viewport.SetZoom(3.25); editor.Viewport.Pan(-230, 120);
                var afterView = editor.Flatten(); Assert(afterView.PixelWidth == original.PixelWidth && afterView.PixelHeight == original.PixelHeight && expected.SequenceEqual(Pixels(afterView)));
                var output = Path.Combine(Settings.Root, "zoomed-editor-export.png"); MediaTools.SavePng(afterView, output);
                Assert(expected.SequenceEqual(Pixels(MediaTools.LoadImage(output))));
                editor.Undo(); Assert(Pixels(editor.Flatten()).SequenceEqual(Pixels(original)));
                editor.Redo(); Assert(Pixels(editor.Flatten()).SequenceEqual(expected));
            } finally { editor.CloseWithoutPrompt(); }
        });
        test("editor cancelled crop preserves redo and crop/rotate restore correct image sizes", () => {
            var editor = Create();
            try {
                editor.SelectTool("矩形"); editor.BeginStroke(new Point(100, 100)); editor.EndStroke(new Point(300, 200)); var marked = Pixels(editor.Flatten());
                editor.Undo(); editor.SelectTool("裁剪"); editor.BeginStroke(new Point(20, 20)); editor.EndStroke(new Point(20, 20)); editor.Redo(); Assert(marked.SequenceEqual(Pixels(editor.Flatten())));
                editor.BeginStroke(new Point(50, 50)); editor.EndStroke(new Point(450, 250)); editor.ConfirmCrop(); Assert(editor.Flatten().PixelWidth == 400 && editor.Flatten().PixelHeight == 200);
                editor.Rotate(); Assert(editor.Flatten().PixelWidth == 200 && editor.Flatten().PixelHeight == 400);
                var rotated = Pixels(editor.Flatten()); editor.Undo(); editor.Redo(); Assert(rotated.SequenceEqual(Pixels(editor.Flatten())));
                editor.SelectTool("橡皮擦"); editor.BeginStroke(new Point(100, 100)); editor.EndStroke(new Point(105, 100)); editor.Undo(); Assert(rotated.SequenceEqual(Pixels(editor.Flatten())));
            } finally { editor.CloseWithoutPrompt(); }
        });

        test("pending crop adjusts all eight handles, clamps, moves and commits only on Enter", () => {
            var editor = Create();
            try {
                var root = (FrameworkElement)editor.Content;
                using var source = new System.Windows.Interop.HwndSource(new System.Windows.Interop.HwndSourceParameters("Crop keys") {
                    Width = 1, Height = 1, WindowStyle = 0
                });
                void Drag(Point from, Point to) { editor.BeginStroke(from); editor.MoveStroke(to); editor.EndStroke(to); }
                void KeyPress(Key key) {
                    var args = new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                    editor.RaiseEvent(args); Assert(args.Handled);
                }
                editor.SelectTool("矩形"); Drag(new(110,110), new(230,180));
                var shape = editor.Shapes.Single().Bounds;
                editor.SelectTool("文字"); editor.BeginStroke(new(160,150));
                TextChecks.Descendants(root).OfType<TextBox>().Single(t => t.AcceptsReturn && !t.IsReadOnly).Text = "裁剪";
                editor.SelectTool("裁剪");
                var before = Pixels(editor.Flatten());
                Drag(new(50,50),new(450,250));
                Assert(editor.PendingCrop == new Rect(50,50,400,200));
                editor.Viewport.SetZoom(1.5);
                foreach (var handle in new[] { new Point(50,50), new(250,50), new(450,50), new(450,150),
                    new(450,250), new(250,250), new(50,250), new(50,150) }) {
                    var delta = new Vector(handle.X == 250 ? 0 : 7, handle.Y == 150 ? 0 : 5);
                    Drag(handle, handle + delta);
                    Assert(editor.PendingCrop == new Rect(new Point(handle.X == 50 ? 57 : 50,handle.Y == 50 ? 55 : 50),
                        new Point(handle.X == 450 ? 457 : 450,handle.Y == 250 ? 255 : 250)));
                    Drag(handle + delta, handle);
                }
                Drag(new(250,150),new(-100,-100)); Assert(editor.PendingCrop == new Rect(0,0,400,200));
                Drag(new(200,100),new(260,140)); Assert(editor.PendingCrop == new Rect(60,40,400,200));
                Assert(Pixels(editor.Flatten()).SequenceEqual(before));
                KeyPress(Key.Enter);
                Assert(!editor.HasPendingCrop && editor.Flatten().PixelWidth == 400 && editor.Flatten().PixelHeight == 200);
                Assert(editor.Texts.Single() is { X:100,Y:110 } && editor.Shapes.Single().Bounds.TopLeft == shape.TopLeft - new Vector(60,40));
                var after = Pixels(editor.Flatten());
                editor.Undo(); Assert(before.SequenceEqual(Pixels(editor.Flatten())));
                Drag(new(10,10),new(12.9,90)); Assert(!editor.HasPendingCrop);
                Drag(new(10,10),new(300,200)); Drag(new(300,200),new(-1,-1));
                Assert(editor.PendingCrop == new Rect(10,10,3,3));
                KeyPress(Key.Escape); Assert(app.Windows.OfType<EditorWindow>().Contains(editor) && !editor.HasPendingCrop);
                Drag(new(30,30),new(400,200)); editor.CancelCrop(); Assert(!editor.HasPendingCrop);
                Drag(new(30,30),new(400,200)); KeyPress(Key.Q); Assert(!editor.HasPendingCrop);
                Assert(TextChecks.Descendants(root).OfType<RadioButton>().Single(b => Equals(b.ToolTip,"选择 · Q")).IsChecked == true);
                KeyPress(Key.B);
                Assert(TextChecks.Descendants(root).OfType<RadioButton>().Single(b => Equals(b.ToolTip,"画笔 · B")).IsChecked == true);
                editor.SelectTool("裁剪"); Drag(new(30,30),new(400,200));
                editor.Redo(); Assert(!editor.HasPendingCrop && after.SequenceEqual(Pixels(editor.Flatten())));
                DataObject? published = null;
                editor.PublishResult = data => published = data;
                TextChecks.Descendants(root).OfType<Button>().Single(b => (b.ToolTip as string)?.StartsWith("复制结果") == true)
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert(published != null && ClipboardImage.Excluded(published) && after.SequenceEqual(Pixels(ClipboardImage.Read(published)!)));
                Assert(TextChecks.Descendants(root).OfType<TextBlock>().Any(t => t.Text == "已复制编辑结果"));
            } finally { editor.CloseWithoutPrompt(); }
        });

        test("pending crop buttons, save cancellation, rotate and undo keep document state consistent", () => {
            var editor = Create();
            try {
                var root = (FrameworkElement)editor.Content;
                var original = editor.Flatten();
                editor.Rotate(); editor.SelectTool("裁剪");
                void Frame() {
                    editor.BeginStroke(new(20,20)); editor.EndStroke(new(260,220));
                    root.UpdateLayout(); Assert(editor.HasPendingCrop);
                }
                void Click(string label) => TextChecks.Descendants(root).OfType<Button>().Single(b => Equals(b.Content,label))
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Frame(); Click("取消 (Esc)"); Assert(!editor.HasPendingCrop);
                Frame(); editor.ConfirmSaveTarget = _ => SaveTargetDecision.Cancel;
                TextChecks.Descendants(root).OfType<Button>().Single(b => Equals(b.ToolTip,EditorSave.Hint))
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert(!editor.HasPendingCrop && !editor.IsSaving);
                Frame(); editor.Undo(); Assert(!editor.HasPendingCrop && Pixels(original).SequenceEqual(Pixels(editor.Flatten())));
                Frame(); editor.Rotate(); Assert(!editor.HasPendingCrop && editor.Flatten().PixelWidth == original.PixelHeight);
                Frame(); Click("确认裁剪 (Enter)");
                Assert(!editor.HasPendingCrop && editor.Flatten().PixelWidth == 240 && editor.Flatten().PixelHeight == 200);
            } finally { editor.CloseWithoutPrompt(); }
        });

        // The standalone object/transform harnesses do not initialize the app services.
        if (app.Line == null || app.Store == null) return;
        test("edit reuses a minimized editor for the same normalized path", () => {
            var editor = Create();
            try {
                editor.WindowState = WindowState.Minimized;
                app.Edit(new Photo { Path = Path.Combine(Path.GetDirectoryName(photo.Path)!, ".", Path.GetFileName(photo.Path).ToUpperInvariant()) });
                Assert(app.Windows.OfType<EditorWindow>().Single() == editor && editor.WindowState == WindowState.Normal);
            } finally { editor.CloseWithoutPrompt(); }
        });
        test("cancelled editor close blocks tray exit and update without duplicate prompts", () => {
            var editor = Create();
            try {
                int prompts = 0;
                var shutdown = false;
                editor.Rotate();
                editor.ConfirmDiscard = () => { prompts++; return MessageBoxResult.Cancel; };
                var exit = app.ExitAfterPendingWork(() => shutdown = true);
                Assert(exit.IsCompletedSuccessfully && !exit.Result && !shutdown && !app.WorkBlocked && prompts == 1);
                var update = app.ApplyPreparedUpdateCore(() => throw new Exception("Update launched"), () => shutdown = true);
                Assert(update.IsCompletedSuccessfully && !update.Result && !shutdown && !app.WorkBlocked && prompts == 2);
                Assert(editor.IsDirty && app.Windows.OfType<EditorWindow>().Contains(editor));
            } finally { editor.CloseWithoutPrompt(); }
        });
        foreach (var modified in new[] { false, true })
        test(modified ? "externally changed inbox image protects replacement on cancel and copy" : "external image save offers cancel and copy to inbox", () => {
            Directory.CreateDirectory(Settings.Inbox);
            var path = Path.Combine(modified ? Settings.Inbox : Settings.Root, "protected.png");
            File.Copy(photo.Path, path, true);
            var editor = new EditorWindow(app, new Photo { Path = path });
            try {
                editor.Rotate();
                if (modified) MediaTools.SavePng(MediaTools.VideoPlaceholder(), path);
                var before = File.ReadAllBytes(path);
                var count = app.Store.Collection.Count;
                int prompts = 0;
                editor.ConfirmDiscard = () => MessageBoxResult.Yes;
                editor.ConfirmSaveTarget = changed => {
                    Assert(changed == modified);
                    return ++prompts == 1 ? SaveTargetDecision.Cancel : SaveTargetDecision.SaveCopy;
                };
                editor.Close();
                Assert(prompts == 1 && editor.IsDirty && !editor.IsSaving && app.Store.Collection.Count == count);
                Assert(before.SequenceEqual(File.ReadAllBytes(path)));
                var drain = app.CloseEditorsBeforeShutdown();
                Assert(editor.IsSaving && editor.PendingSaveTask != null && !drain.IsCompleted);
                var frame = new DispatcherFrame();
                var wait = drain.WaitAsync(TimeSpan.FromSeconds(10));
                wait.GetAwaiter().OnCompleted(() => frame.Continue = false);
                Dispatcher.PushFrame(frame);
                Assert(wait.GetAwaiter().GetResult() && prompts == 2 && !editor.IsDirty && !editor.IsSaving);
                Assert(before.SequenceEqual(File.ReadAllBytes(path)) && app.Store.Collection.Count == count + 1);
                var copy = app.Store.Collection[^1];
                Assert(copy.InInbox && Path.GetFileName(copy.Path).StartsWith("protected edited"));
                Assert(MediaTools.LoadImage(copy.Path).PixelWidth == MediaTools.LoadImage(photo.Path).PixelHeight);
            } finally { if (app.Windows.OfType<EditorWindow>().Contains(editor)) editor.CloseWithoutPrompt(); }
        });
    }
}
