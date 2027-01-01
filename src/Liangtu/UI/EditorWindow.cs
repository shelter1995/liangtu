using System.Windows.Shapes;
namespace Liangtu;

public sealed partial class EditorWindow : Window
{
    readonly App app;
    readonly Photo photo;
    readonly FileVersionStamp? sourceStamp;
    readonly bool needsSeparateEdit;
    readonly EditHistory history;
    readonly Canvas canvas = new() { Background = Brushes.Transparent, ClipToBounds = true };
    readonly Image image = new();
    readonly EditorViewport viewport;
    sealed class StatusLabel : TextBlock
    {
        static StatusLabel()
        {
            TextProperty.OverrideMetadata(typeof(StatusLabel), new FrameworkPropertyMetadata(
                (source, _) => ((StatusLabel)source).Foreground = Theme.Muted));
        }
        public void Error(string message)
        {
            Text = message;
            Foreground = Theme.Token("DangerInk");
        }
    }
    readonly StatusLabel status = new();
    readonly TextBlock dimensions = new(), zoomLabel = new();
    readonly Dictionary<Key, RadioButton> toolKeys = new();
    Button undoButton = null!, redoButton = null!;
    string tool = "画笔";
    Color color = Color.FromRgb(226, 77, 64);
    double brushWidth = 4;
    Point? start;
    Point eraseLast;
    Point lastPointer;
    Shape? active;
    Polyline? stroke;
    RasterEraser? eraser;
    bool saving, discardConfirmed;
    internal bool IsDirty => history.IsDirty;
    internal bool IsSaving => saving;
    internal Task? PendingSaveTask { get; private set; }
    internal string PhotoPath => System.IO.Path.GetFullPath(photo.Path);
    internal Func<MessageBoxResult>? ConfirmDiscard { get; set; }
    internal Func<bool, SaveTargetDecision>? ConfirmSaveTarget { get; set; }
    internal void CloseWithoutPrompt() { discardConfirmed = true; Close(); }
    internal EditorViewport Viewport => viewport;
    bool Drawing => start != null || eraser != null || selectionStart != null;

    public EditorWindow(App app, Photo photo)
    {
        this.app = app; this.photo = photo;
        sourceStamp = FileVersionStamp.Capture(photo.Path);
        history = new EditHistory(MediaTools.LoadImage(photo.Path));
        needsSeparateEdit = MediaTools.NeedsSeparateEdit(photo.Path);
        color = AnnotationColors.Parse(app.Settings.AnnotationColor);
        InitializeTextDefaults();
        Title = System.IO.Path.GetFileName(photo.Path) + " — 标注";
        Width = Math.Min(1120, SystemParameters.WorkArea.Width - 40);
        Height = Math.Min(800, SystemParameters.WorkArea.Height - 40);
        MinWidth = 760; MinHeight = 460;
        Theme.WindowStyle(this);
        canvas.Children.Add(image); viewport = new EditorViewport(canvas);
        Content = BuildLayout();
        Restore(); InstallObjectMenu();
        System.Windows.Automation.AutomationProperties.SetName(canvas, "图片标注画布");
        canvas.MouseLeftButtonDown += (_, e) => {
            if (viewport.PanMode || viewport.SpaceHeld) return;
            viewport.Focus();
            BeginStroke(e.GetPosition(canvas), Keyboard.Modifiers.HasFlag(ModifierKeys.Alt), e.ClickCount);
            if (Drawing) canvas.CaptureMouse();
            e.Handled = true;
        };
        canvas.MouseMove += (_, e) => { var point = e.GetPosition(canvas); UpdateObjectCursor(point); if (Drawing) { MoveStroke(point, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)); e.Handled = true; } };
        canvas.MouseLeftButtonUp += (_, e) => { if (Drawing) { EndStroke(e.GetPosition(canvas), Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)); if (Mouse.Captured == canvas) canvas.ReleaseMouseCapture(); e.Handled = true; } };
        canvas.LostMouseCapture += (_, _) => { if (Drawing) CancelStroke(); };
        PreviewKeyDown += OnKey;
        PreviewKeyUp += (_, e) => {
            if (e.Key == Key.Space && e.OriginalSource is not TextBox) { viewport.SpaceHeld = false; e.Handled = true; }
            else if (e.Key is Key.LeftShift or Key.RightShift && UpdateShapeConstraint(Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift))) e.Handled = true;
        };
        Deactivated += (_, _) => { viewport.SpaceHeld = false; viewport.EndPan(); CancelStroke(); };
        Closing += (_, e) => {
            if (saving) { e.Cancel = true; return; }
            CancelStroke(); CommitText();
            if (discardConfirmed || !IsDirty) return;
            var choice = ConfirmDiscard?.Invoke() ?? MessageBox.Show(this,
                "图片标注尚未保存。\n\n选择“是”保存后关闭，“否”放弃修改并关闭，“取消”继续编辑。",
                "晾图", MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Cancel);
            if (choice == MessageBoxResult.No) { discardConfirmed = true; return; }
            e.Cancel = true;
            if (choice == MessageBoxResult.Yes) Save();
        };
    }
    void Restore()
    {
        canvas.Children.Clear(); canvas.Children.Add(image);
        var bitmap = history.Current.Image; image.Source = bitmap;
        image.Width = canvas.Width = bitmap.PixelWidth; image.Height = canvas.Height = bitmap.PixelHeight;
        viewport.SetImageSize(bitmap.PixelWidth, bitmap.PixelHeight);
        texts.Clear(); texts.AddRange(history.Current.Texts);
        shapes.Clear(); shapes.AddRange(history.Current.Shapes);
        editingText = null;
        if (!texts.Any(t => t.Id == selectedText)) selectedText = null;
        if (!shapes.Any(s => s.Id == selectedShape)) selectedShape = null;
        RebuildShapeViews(); RebuildTextViews();
        dimensions.Text = $"{bitmap.PixelWidth} × {bitmap.PixelHeight} px";
        undoButton.IsEnabled = history.CanUndo; redoButton.IsEnabled = history.CanRedo;
    }
    internal BitmapSource Flatten(bool includeText = true)
    {
        // View transforms live on the parent, never on this image-pixel canvas.
        canvas.Measure(new Size(canvas.Width, canvas.Height)); canvas.Arrange(new Rect(0, 0, canvas.Width, canvas.Height)); canvas.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)canvas.Width, (int)canvas.Height, 96, 96, PixelFormats.Pbgra32);
        textLayer.Visibility = Visibility.Hidden; selectionLayer.Visibility = Visibility.Hidden;
        try { bitmap.Render(canvas); }
        finally { textLayer.Visibility = Visibility.Visible; selectionLayer.Visibility = Visibility.Visible; }
        if (includeText) {
            var export = new Canvas { Width = canvas.Width, Height = canvas.Height, ClipToBounds = true };
            foreach (var text in texts) {
                var label = text.CreateLabel(); label.RenderTransform = new RotateTransform(text.Angle);
                Canvas.SetLeft(label, text.X); Canvas.SetTop(label, text.Y); export.Children.Add(label);
            }
            export.Measure(new Size(canvas.Width, canvas.Height)); export.Arrange(new Rect(0, 0, canvas.Width, canvas.Height)); export.UpdateLayout();
            bitmap.Render(export);
        }
        bitmap.Freeze(); return bitmap;
    }
    void Commit(BitmapSource bitmap, BitmapSource? baseline = null)
    {
        history.Commit(bitmap, baseline ?? history.Current.Baseline, texts.Where(t => !string.IsNullOrWhiteSpace(t.Text)).ToArray(), shapes); Restore();
    }
    internal void Undo()
    {
        if (draggingWidth) return;
        if (Drawing) { CancelStroke(); return; }
        CancelCrop();
        CommitText();
        if (history.Undo()) { Restore(); status.Text = "已撤销"; }
    }
    internal void Redo()
    {
        if (tool == "裁剪" && Drawing) { CancelCrop(); return; }
        if (Drawing || draggingWidth) return;
        CancelCrop();
        CommitText();
        if (history.Redo()) { Restore(); status.Text = "已重做"; }
    }
    internal void Rotate()
    {
        CancelCrop(); CancelStroke(); CommitText();
        var rotated = new TransformedBitmap(history.Current.Image, new RotateTransform(90)); rotated.Freeze();
        var baseline = new TransformedBitmap(history.Current.Baseline, new RotateTransform(90)); baseline.Freeze();
        for (int i = 0; i < texts.Count; i++) texts[i] = texts[i].Rotate(canvas.Height);
        for (int i = 0; i < shapes.Count; i++) shapes[i] = shapes[i].Rotate(canvas.Height);
        Commit(rotated, baseline);
    }
    Point Bounded(Point point) => new(Math.Clamp(point.X, 0, canvas.Width), Math.Clamp(point.Y, 0, canvas.Height));
    internal void BeginStroke(Point point, bool drawThrough = false, int clickCount = 1)
    {
        if (Drawing || tool == "平移" || viewport.SpaceHeld || viewport.PanMode) return;
        lastPointer = point;
        var p = Bounded(point);
        CommitText(); editingText = null;
        if (tool == "裁剪") {
            if (HasSelection) { selectedText = selectedShape = null; RebuildTextViews(); }
            BeginCrop(point); return;
        }
        if (!drawThrough && tool != "橡皮擦") {
            if (TryBeginTransform(point)) return;
            BeginSelection(p);
            if (HasSelection) {
                if (clickCount >= 2 && selectedText is Guid textId) { selectionStart = null; shapeBefore = null; textBefore = null; SelectText(textId); }
                return;
            }
            if (tool == "选择") return;
        }
        selectedText = selectedShape = null; RebuildTextViews(); UpdateSelectionView();
        if (tool == "文字")
        {
            AddText(p); return;
        }
        if (tool == "橡皮擦")
        {
            eraser = new RasterEraser(history.Current.Image, history.Current.Baseline); eraseLast = p;
            eraser.Erase(p, p, brushWidth * 5); EraseObjects(p, p); image.Source = eraser.Image; return;
        }
        start = p;
        if (tool is "画笔" or "荧光笔")
        {
            stroke = new Polyline { Stroke = new SolidColorBrush(color), StrokeThickness = brushWidth * (tool == "荧光笔" ? 6 : 1), Opacity = tool == "荧光笔" ? .35 : 1, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
            stroke.Points.Add(p); stroke.Points.Add(new Point(p.X + .01, p.Y)); active = stroke;
        }
        else
        {
            active = tool switch { "直线" or "箭头" => new System.Windows.Shapes.Path(), "圆形" => new Ellipse(), _ => new Rectangle() };
            active.Stroke = new SolidColorBrush(color); active.StrokeThickness = brushWidth; active.Fill = Brushes.Transparent;
        }
        canvas.Children.Add(active);
    }
    internal void MoveStroke(Point point, bool constrain = false)
    {
        lastPointer = point;
        var q = Bounded(point);
        if (tool == "裁剪" && start is Point anchor) { MoveCrop(anchor, q); return; }
        if (selectionStart != null) { DragSelection(point, constrain); return; }
        if (eraser != null) { eraser.Erase(eraseLast, q, brushWidth * 5); EraseObjects(eraseLast, q); eraseLast = q; return; }
        if (start is not Point p || active == null) return;
        if (stroke != null) { stroke.Points.Add(q); return; }
        if (active is System.Windows.Shapes.Path path)
        {
            q = ShapeBounds.LineEnd(p, point, new Size(canvas.Width, canvas.Height), constrain);
            if ((q - p).Length < .5) { path.Data = Geometry.Empty; return; }
            var geometry = new StreamGeometry();
            using (var c = geometry.Open()) {
                c.BeginFigure(p, false, false); c.LineTo(q, true, false);
                if (tool == "箭头") {
                    var angle = Math.Atan2(q.Y - p.Y, q.X - p.X); var length = brushWidth * 6;
                    c.BeginFigure(new Point(q.X - length * Math.Cos(angle - .5), q.Y - length * Math.Sin(angle - .5)), false, false);
                    c.LineTo(q, true, false); c.LineTo(new Point(q.X - length * Math.Cos(angle + .5), q.Y - length * Math.Sin(angle + .5)), true, false);
                }
            }
            path.Data = geometry;
        }
        else { var rect = ShapeBounds.Calculate(p, point, new Size(canvas.Width, canvas.Height), constrain && (tool is "矩形" or "圆形")); Canvas.SetLeft(active, rect.X); Canvas.SetTop(active, rect.Y); active.Width = rect.Width; active.Height = rect.Height; }
    }
    internal bool UpdateShapeConstraint(bool constrain)
    {
        if (selectionStart != null) { DragSelection(lastPointer, constrain); return true; }
        if (start == null || active == null || tool is not ("矩形" or "圆形" or "直线" or "箭头")) return false;
        MoveStroke(lastPointer, constrain); return true;
    }
    internal void EndStroke(Point point, bool constrain = false)
    {
        if (!Drawing) return;
        MoveStroke(point, constrain);
        if (selectionStart != null) { EndSelection(); return; }
        if (tool == "裁剪") {
            ClearGesture();
            if (HasPendingCrop) status.Text = "拖动边角调整 · 框内移动 · Enter 确认 · Esc 取消";
            UpdateSelectionView();
        }
        else if (active is Rectangle or Ellipse && (active.Width < .5 || active.Height < .5)) { ClearGesture(); Restore(); }
        else if (active is System.Windows.Shapes.Path path && (path.Data == null || path.Data.IsEmpty())) { ClearGesture(); Restore(); }
        else if (eraser == null && stroke == null && start is Point origin && (Bounded(point) - origin).Length < .5) { ClearGesture(); Restore(); }
        else if (eraser != null) { var bitmap = eraser.Image; bitmap.Freeze(); ClearGesture(); Commit(bitmap); }
        else {
            Guid? created = null;
            if (active != null) { var shape = ShapeAnnotation.FromView(active); shapes.Add(shape); created = shape.Id; }
            ClearGesture(); Commit(history.Current.Image); selectedShape = created; UpdateSelectionView();
        }
    }
    void ClearGesture() { start = null; active = null; stroke = null; eraser = null; selectionStart = null; shapeBefore = null; textBefore = null; transformHandle = null; }
    void CancelStroke()
    {
        if (!Drawing) return;
        if (tool == "裁剪") { CancelCrop(); return; }
        ClearGesture(); if (Mouse.Captured == canvas) canvas.ReleaseMouseCapture(); Restore();
    }
    void OnKey(object sender, KeyEventArgs e)
    {
        if (saving) return;
        if(AnnotationTextEditor.HasComposition(e.OriginalSource as DependencyObject))return;
        if (tool == "裁剪" && (HasPendingCrop || Drawing) && e.Key is Key.Enter or Key.Escape) {
            if (e.Key == Key.Escape) CancelCrop(); else ConfirmCrop();
            e.Handled = true; return;
        }
        if (e.Key == Key.C && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift)) {
            CopyResult(); e.Handled = true; return;
        }
        if (EditorSave.IsShortcut(e)) {
            StartSave(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)); e.Handled = true; return;
        }
        if(AnnotationControls.IsRangeInput(e.OriginalSource as DependencyObject)){
            var modifiers=Keyboard.Modifiers;
            if(e.Key==Key.Z&&modifiers==ModifierKeys.Control){Undo();e.Handled=true;}
            else if(e.Key==Key.Y&&modifiers==ModifierKeys.Control||e.Key==Key.Z&&modifiers==(ModifierKeys.Control|ModifierKeys.Shift)){Redo();e.Handled=true;}
            return;
        }
        if(AnnotationControls.IsAttributeInput(e.OriginalSource as DependencyObject))return;
        if (e.OriginalSource is ComboBox || e.OriginalSource is System.Windows.Controls.Primitives.ToggleButton and not RadioButton) return;
        if (e.OriginalSource is TextBox) {
            if (e.Key == Key.Escape && selectedText != null) { CommitText(); editingText = null; RebuildTextViews(); UpdateSelectionView(); viewport.Focus(); e.Handled = true; }
            return;
        }
        if (e.Key is Key.LeftShift or Key.RightShift && UpdateShapeConstraint(true)) { e.Handled = true; return; }
        if (e.Key == Key.Space && e.OriginalSource is System.Windows.Controls.Primitives.ButtonBase) return;
        var mods = Keyboard.Modifiers;
        if (e.Key == Key.Z && mods == ModifierKeys.Control) Undo();
        else if (e.Key == Key.Y && mods == ModifierKeys.Control || e.Key == Key.Z && mods == (ModifierKeys.Control | ModifierKeys.Shift)) Redo();
        else if (e.Key == Key.Escape && e.IsRepeat) { e.Handled = true; return; }
        else if (e.Key == Key.Escape) { if (Drawing) CancelStroke(); else if (HasSelection) ClearSelection(); else Close(); }
        else if (e.Key == Key.Delete && HasSelection && !Drawing) DeleteSelection();
        else if (e.Key == Key.Space && mods == ModifierKeys.None) viewport.SpaceHeld = true;
        else if (Drawing) return;
        else if (e.Key == Key.C && mods == ModifierKeys.Control) CopySelection();
        else if (e.Key == Key.V && mods == ModifierKeys.Control) PasteSelection();
        else if (e.Key == Key.D && mods == ModifierKeys.Control && HasSelection) DuplicateSelection();
        else if (e.Key is Key.Left or Key.Right or Key.Up or Key.Down && mods is ModifierKeys.None or ModifierKeys.Shift && HasSelection) {
            double step = mods == ModifierKeys.Shift ? 10 : 1;
            NudgeSelection(new Vector(e.Key == Key.Left ? -step : e.Key == Key.Right ? step : 0, e.Key == Key.Up ? -step : e.Key == Key.Down ? step : 0));
        }
        else if (e.Key is Key.Add or Key.OemPlus) viewport.ZoomBy(1.25);
        else if (e.Key is Key.Subtract or Key.OemMinus) viewport.ZoomBy(.8);
        else if (e.Key is Key.D0 or Key.NumPad0 && mods == ModifierKeys.Control || e.Key == Key.F && mods == ModifierKeys.None) viewport.Fit();
        else if (e.Key is Key.D1 or Key.NumPad1 && mods == ModifierKeys.Control) viewport.SetZoom(1);
        else if (e.Key is Key.Left or Key.Right or Key.Up or Key.Down && mods is ModifierKeys.None or ModifierKeys.Shift && viewport.IsKeyboardFocusWithin) {
            double step = mods == ModifierKeys.Shift ? 160 : 40;
            viewport.Pan(e.Key == Key.Left ? -step : e.Key == Key.Right ? step : 0, e.Key == Key.Up ? -step : e.Key == Key.Down ? step : 0);
        }
        else if (mods == ModifierKeys.None && toolKeys.TryGetValue(e.Key, out var button)) button.IsChecked = true;
        else return;
        e.Handled = true;
    }
    internal Action<DataObject> PublishResult { get; set; } = data => Clipboard.SetDataObject(data, true);
    void CopyResult()
    {
        if (saving || Drawing) return;
        try {
            CommitText();
            var bitmap = Flatten();
            var data = new DataObject();
            data.SetImage(bitmap);
            data.SetData("Liangtu.Internal", true);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var png = new MemoryStream();
            encoder.Save(png);
            data.SetData("PNG", new MemoryStream(png.ToArray(), false));
            PublishResult(data);
            status.Text = "已复制编辑结果";
        } catch (Exception ex) { status.Error("复制失败 · " + ex.Message); }
    }
    void Save() => StartSave(false);
    void StartSave(bool saveCopy)
    {
        if (saving) return;
        CancelCrop(); CancelStroke(); CommitText();
        if (!saveCopy && !IsDirty) { Close(); return; }
        var currentStamp = FileVersionStamp.Capture(photo.Path);
        var decision = saveCopy || needsSeparateEdit ? SaveTargetDecision.SaveCopy
            : EditorSave.ChooseTarget(this, photo, sourceStamp != null && currentStamp != sourceStamp, ConfirmSaveTarget);
        if (decision == SaveTargetDecision.Cancel) return;
        SetSaving(true);
        PendingSaveTask = SaveAsync(decision == SaveTargetDecision.SaveCopy, currentStamp);
    }
    void SetSaving(bool busy)
    {
        saving = busy;
        toolBar.IsEnabled = propertyBar.IsEnabled = viewport.IsEnabled = !busy;
        saveProgress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        if (busy) status.Text = "正在保存…";
    }
    async Task SaveAsync(bool copy, FileVersionStamp? currentStamp)
    {
        // Let the original Closing event return before a successful save closes the window.
        await Dispatcher.Yield(DispatcherPriority.Background);
        try {
            var bitmap = Flatten();
            if (copy) {
                var target = FileRules.UniquePath(Settings.Inbox, System.IO.Path.GetFileNameWithoutExtension(photo.Path) + " edited.png");
                await Task.Run(() => MediaTools.SavePng(bitmap, target, overwrite: false));
                await app.Store.Add(target);
            } else {
                await Task.Run(() => MediaTools.SavePng(bitmap, photo.Path, overwrite: currentStamp != null, expected: currentStamp));
                await app.Store.Reload(photo);
            }
            history.MarkSaved(); saving = false; Close();
        } catch (Exception e) {
            SetSaving(false);
            status.Error("保存失败 · " + e.Message);
            MessageBox.Show(this, "保存失败。\n" + e.Message, "晾图");
        }
        finally { PendingSaveTask = null; }
    }
}
