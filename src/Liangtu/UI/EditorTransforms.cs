namespace Liangtu;

public sealed partial class EditorWindow
{
    enum CropPart { New, Move, TopLeft, Top, TopRight, Right, BottomRight, Bottom, BottomLeft, Left }
    Rect? pendingCrop;
    Rect cropOrigin;
    CropPart cropPart;
    CropGuide? cropGuide;
    Border? cropActions;
    internal bool HasPendingCrop => pendingCrop.HasValue;
    internal Rect? PendingCrop => pendingCrop;

    static IEnumerable<(CropPart part, Point point)> CropHandles(Rect r)
    {
        double x = r.X + r.Width / 2, y = r.Y + r.Height / 2;
        yield return (CropPart.TopLeft, r.TopLeft);
        yield return (CropPart.Top, new Point(x,r.Top));
        yield return (CropPart.TopRight, r.TopRight);
        yield return (CropPart.Right, new Point(r.Right,y));
        yield return (CropPart.BottomRight, r.BottomRight);
        yield return (CropPart.Bottom, new Point(x,r.Bottom));
        yield return (CropPart.BottomLeft, r.BottomLeft);
        yield return (CropPart.Left, new Point(r.Left,y));
    }
    CropPart HitCrop(Point p)
    {
        if (pendingCrop is not Rect r) return CropPart.New;
        var hit = r.Contains(p) ? CropPart.Move : CropPart.New;
        double nearest = 14 / viewport.Zoom;
        // Keep a draggable interior even when the handles nearly touch.
        if (hit == CropPart.Move) nearest = Math.Min(nearest, Math.Min(r.Width,r.Height) * .4);
        foreach (var (part, point) in CropHandles(r)) {
            double distance = (point - p).Length;
            if (distance <= nearest) { nearest = distance; hit = part; }
        }
        return hit;
    }
    Cursor CropCursor(Point p)
    {
        var hit = start != null ? cropPart : HitCrop(p);
        cropGuide?.Highlight(hit);
        return hit switch {
            CropPart.TopLeft or CropPart.BottomRight => Cursors.SizeNWSE,
            CropPart.TopRight or CropPart.BottomLeft => Cursors.SizeNESW,
            CropPart.Top or CropPart.Bottom => Cursors.SizeNS,
            CropPart.Left or CropPart.Right => Cursors.SizeWE,
            CropPart.Move => Cursors.SizeAll,
            _ => Cursors.Cross
        };
    }
    void BeginCrop(Point p)
    {
        cropPart = HitCrop(p);
        cropOrigin = pendingCrop ?? Rect.Empty;
        start = Bounded(p);
        if (cropPart == CropPart.New) {
            pendingCrop = null;
            status.Text = "拖动选择保留区域";
        }
        UpdateSelectionView();
    }
    void MoveCrop(Point anchor, Point p)
    {
        var r = cropOrigin;
        double dx = Math.Round(p.X - anchor.X), dy = Math.Round(p.Y - anchor.Y);
        if (cropPart == CropPart.New) {
            r = new Rect(anchor,p);
            pendingCrop = r.Width < 3 || r.Height < 3 ? null :
                new Rect(new Point(Math.Floor(r.Left), Math.Floor(r.Top)), new Point(Math.Floor(r.Right), Math.Floor(r.Bottom)));
        } else if (cropPart == CropPart.Move) {
            r.X = Math.Clamp(r.X + dx, 0, canvas.Width - r.Width);
            r.Y = Math.Clamp(r.Y + dy, 0, canvas.Height - r.Height);
            pendingCrop = r;
        } else {
            double l = r.Left, t = r.Top, b = r.Bottom, right = r.Right;
            if (cropPart is CropPart.TopLeft or CropPart.Left or CropPart.BottomLeft) l = Math.Clamp(l + dx, 0, right - 3);
            if (cropPart is CropPart.TopRight or CropPart.Right or CropPart.BottomRight) right = Math.Clamp(right + dx, l + 3, canvas.Width);
            if (cropPart is CropPart.TopLeft or CropPart.Top or CropPart.TopRight) t = Math.Clamp(t + dy, 0, b - 3);
            if (cropPart is CropPart.BottomLeft or CropPart.Bottom or CropPart.BottomRight) b = Math.Clamp(b + dy, t + 3, canvas.Height);
            pendingCrop = new Rect(l, t, right - l, b - t);
        }
        UpdateSelectionView();
    }
    internal void CancelCrop()
    {
        if (tool != "裁剪" || (!HasPendingCrop && start == null)) return;
        pendingCrop = null; start = null;
        cropGuide?.Highlight(CropPart.New);
        if (Mouse.Captured == canvas) canvas.ReleaseMouseCapture();
        UpdateSelectionView();
        status.Text = "拖动选择保留区域";
    }
    internal void ConfirmCrop()
    {
        if (pendingCrop is not Rect rect) return;
        CancelCrop();
        var area = new Int32Rect((int)rect.X, (int)rect.Y, (int)rect.Width, (int)rect.Height);
        var cropped = new CroppedBitmap(history.Current.Image, area); cropped.Freeze();
        var baseline = new CroppedBitmap(history.Current.Baseline, area); baseline.Freeze();
        for (int i = 0; i < texts.Count; i++) texts[i] = texts[i].Crop(area.X, area.Y);
        texts.RemoveAll(t => !TextBounds(t).IntersectsWith(new Rect(rect.Size)));
        for (int i = 0; i < shapes.Count; i++) shapes[i] = shapes[i].Crop(rect);
        shapes.RemoveAll(s => s.Bounds.IsEmpty);
        Commit(cropped, baseline);
        status.Text = "已裁剪 · Ctrl+Z 撤销";
        viewport.Focus();
    }

    static Border FloatingBar(params Button[] buttons)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var button in buttons) {
            button.Height = 32;
            button.MinWidth = 48;
            button.Padding = new Thickness(8,0,8,0);
            button.Margin = new Thickness(row.Children.Count == 0 ? 0 : 8,0,0,0);
            button.FontSize = 12;
            button.Focusable = false;
            row.Children.Add(button);
        }
        var bar = new Border {
            Child = row, Padding = new Thickness(5), Background = Theme.ControlSurface,
            BorderBrush = Theme.Outline, BorderThickness = new Thickness(1),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 8, Direction = 270, ShadowDepth = 2, Opacity = .16 }
        };
        bar.SetResourceReference(Border.CornerRadiusProperty, "ControlRadius");
        return bar;
    }
    static Button CropButton(string label, string shortcut, Action action, bool primary = false)
    {
        // Keep the full command name available to automation while showing only the caption.
        var command = $"{label} ({shortcut})";
        var button = primary ? Theme.Primary(command, action) : Theme.Button(command, action);
        var caption = new FrameworkElementFactory(typeof(TextBlock));
        caption.SetValue(TextBlock.TextProperty, label);
        button.ContentTemplate = new DataTemplate { VisualTree = caption };
        ToolbarVisual.Hint(button, command);
        return button;
    }

    void DrawCrop(Rect rect)
    {
        double z = viewport.Zoom;
        var visible = ViewportArea(8 / z);
        if (cropGuide == null) {
            cropGuide = new CropGuide();
            cropGuide.MouseMove += (_,e) => cropGuide.Cursor = CropCursor(e.GetPosition(canvas));
            cropGuide.MouseLeave += (_,_) => cropGuide.Highlight(CropPart.New);
            cropGuide.MouseLeftButtonDown += (_,e) => {
                if (viewport.SpaceHeld || viewport.PanMode || Drawing) return;
                viewport.Focus(); BeginStroke(e.GetPosition(canvas));
                if (Drawing) canvas.CaptureMouse();
                e.Handled = true;
            };
        }
        if (cropGuide.Parent == null) {
            selectionLayer.Children.Clear();
            selectionLayer.Children.Add(cropGuide);
        }
        if (Drawing) {
            if (cropActions != null) selectionLayer.Children.Remove(cropActions);
            cropGuide.SetFrame(rect, visible, z, new Size(canvas.Width,canvas.Height), Rect.Empty);
            return;
        }
        cropActions ??= FloatingBar(CropButton("确认裁剪", "Enter", ConfirmCrop, true), CropButton("取消", "Esc", CancelCrop));
        if (cropActions.Parent == null) selectionLayer.Children.Add(cropActions);
        cropActions.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double width = cropActions.DesiredSize.Width / z, height = cropActions.DesiredSize.Height / z;
        cropActions.RenderTransform = new ScaleTransform(1/z,1/z);
        double x = rect.Left + (rect.Width - width) / 2;
        double below = rect.Bottom + 12/z, above = rect.Top - 12/z - height;
        double y = below + height <= visible.Bottom ? below
            : above >= visible.Top ? above
            : Math.Min(rect.Bottom, visible.Bottom) - height - 20/z;
        x = Math.Clamp(x, visible.Left, Math.Max(visible.Left, visible.Right - width));
        y = Math.Clamp(y, visible.Top, Math.Max(visible.Top, visible.Bottom - height));
        Canvas.SetLeft(cropActions, x);
        Canvas.SetTop(cropActions, y);
        cropGuide.SetFrame(rect, visible, z, new Size(canvas.Width,canvas.Height), new Rect(x,y,width,height));
    }

    sealed class CropGuide : FrameworkElement
    {
        Rect frame, visible, actions;
        double zoom;
        CropPart highlighted;
        public void Highlight(CropPart part)
        {
            if (highlighted == part) return;
            highlighted = part;
            InvalidateVisual();
        }
        public void SetFrame(Rect rect, Rect area, double scale, Size size, Rect actionBounds)
        {
            frame = rect; visible = area; zoom = scale; actions = actionBounds;
            Width = size.Width; Height = size.Height;
            InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc)
        {
            double unit = 1 / zoom;
            var shade = new SolidColorBrush(Color.FromArgb(135, 8, 13, 22));
            dc.DrawGeometry(shade, null, new GeometryGroup { FillRule = FillRule.EvenOdd, Children = {
                new RectangleGeometry(new Rect(RenderSize)), new RectangleGeometry(frame)
            }});
            dc.DrawRectangle(Brushes.Transparent, new Pen(Brushes.Black, 3*unit), frame);
            dc.DrawRectangle(null, new Pen(Brushes.White, 1.5*unit), frame);
            var grid = new Pen(new SolidColorBrush(Color.FromArgb(185,255,255,255)), unit);
            for (int i = 1; i < 3; i++) {
                double x = frame.X + frame.Width*i/3, y = frame.Y + frame.Height*i/3;
                dc.DrawLine(grid, new Point(x,frame.Top), new Point(x,frame.Bottom));
                dc.DrawLine(grid, new Point(frame.Left,y), new Point(frame.Right,y));
            }
            var edge = new Pen(Brushes.Black, unit);
            foreach (var (part,p) in CropHandles(frame)) {
                double w = part is CropPart.Top or CropPart.Bottom ? 16 : 10;
                double h = part is CropPart.Left or CropPart.Right ? 16 : 10;
                bool hot = part == highlighted;
                if (hot) { w += 3; h += 3; }
                dc.DrawRoundedRectangle(hot ? Theme.Accent : Brushes.White, hot ? new Pen(Theme.Token("OnAccent"), unit) : edge,
                    new Rect(p.X-w*unit/2,p.Y-h*unit/2,w*unit,h*unit),2*unit,2*unit);
            }
            var text = new FormattedText($"{frame.Width:0} × {frame.Height:0} px", System.Globalization.CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight, new Typeface(Theme.Font,FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal),
                12*unit, Theme.Ink, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            double width = text.Width + 16*unit, height = text.Height + 8*unit;
            double left = Math.Clamp(frame.Left, visible.Left, Math.Max(visible.Left,visible.Right-width));
            double top = frame.Top - height - 10*unit;
            if (actions.IntersectsWith(new Rect(left,top,width,height))) top = actions.Top - height - 6*unit;
            if (top < visible.Top) top = Math.Max(visible.Top,frame.Top + 12*unit);
            top = Math.Min(top, visible.Bottom-height);
            var radius = Theme.Current.ControlRadius * unit;
            dc.DrawRoundedRectangle(Theme.ControlSurface, new Pen(Theme.Outline, unit), new Rect(left,top,width,height),radius,radius);
            dc.DrawText(text,new Point(left+8*unit,top+4*unit));
        }
    }

    // Handles live in image coordinates; their drawn and hit areas are divided by
    // zoom so they retain the same DIP size as the document zooms.
    internal enum ObjectHandle { TopLeft, TopRight, BottomRight, BottomLeft, Rotate }
    readonly Dictionary<ObjectHandle, Point> transformHandles = new();
    ObjectHandle? transformHandle;
    Rect transformBounds;
    bool ObjectTransformsAvailable => tool is not ("裁剪" or "橡皮擦");

    Rect SelectedBounds => selectedShape is Guid id ? shapes.FirstOrDefault(s => s.Id == id)?.Bounds ?? Rect.Empty
        : texts.FirstOrDefault(t => t.Id == selectedText) is TextAnnotation text ? TextBounds(text) : Rect.Empty;

    Rect ViewportArea(double inset)
    {
        var area = new Rect(0, 0, canvas.Width, canvas.Height);
        if (viewport.ActualWidth > 0 && viewport.ActualHeight > 0) {
            area = new Rect(viewport.TranslatePoint(new Point(), canvas), viewport.TranslatePoint(new Point(viewport.ActualWidth, viewport.ActualHeight), canvas));
        } else {
            // Before the first layout the viewport has no dimensions. Keep the
            // chrome stable until its real viewport arrives on Changed.
            area.Inflate(Math.Max(0, (220 / viewport.Zoom - area.Width) / 2), Math.Max(0, (160 / viewport.Zoom - area.Height) / 2));
        }
        if (area.IsEmpty) return area;
        area.Inflate(-Math.Min(inset, area.Width / 3), -Math.Min(inset, area.Height / 3));
        return area;
    }
    Rect ReachableArea(double inset)
    {
        var area = ViewportArea(inset);
        if (area.IsEmpty) return area;
        // Prefer image edges when they leave space for distinct controls. At
        // very low zoom or extreme aspect ratios use the surrounding viewport.
        if (canvas.Width * viewport.Zoom >= 80) {
            double left = Math.Max(area.Left, inset), right = Math.Min(area.Right, canvas.Width - inset);
            if (right - left >= 40 / viewport.Zoom) { area.X = left; area.Width = right - left; }
        }
        if (canvas.Height * viewport.Zoom >= 100) {
            double top = Math.Max(area.Top, inset), bottom = Math.Min(area.Bottom, canvas.Height - inset);
            if (bottom - top >= 40 / viewport.Zoom) { area.Y = top; area.Height = bottom - top; }
        }
        return area;
    }
    static Point ClampPoint(Point point, Rect area) => new(Math.Clamp(point.X, area.Left, area.Right), Math.Clamp(point.Y, area.Top, area.Bottom));

    void DrawTransformControls()
    {
        transformHandles.Clear();
        var bounds = SelectedBounds;
        if (!ObjectTransformsAvailable || bounds.IsEmpty || editingText != null) return;
        var zoom = viewport.Zoom;
        var visible = ReachableArea(10 / zoom);
        if (visible.IsEmpty) return;
        var frameBounds = bounds; frameBounds.Inflate(4 / zoom, 4 / zoom);
        frameBounds.Inflate(Math.Max(0, (40 / zoom - frameBounds.Width) / 2), Math.Max(0, (40 / zoom - frameBounds.Height) / 2));
        var frame = new System.Windows.Shapes.Rectangle { Width = frameBounds.Width, Height = frameBounds.Height,
            Stroke = Theme.Accent, StrokeThickness = 1 / zoom, StrokeDashArray = new DoubleCollection { 4, 3 }, IsHitTestVisible = false };
        Canvas.SetLeft(frame, frameBounds.X); Canvas.SetTop(frame, frameBounds.Y); selectionLayer.Children.Add(frame);
        transformHandles[ObjectHandle.TopLeft] = ClampPoint(frameBounds.TopLeft, visible);
        transformHandles[ObjectHandle.TopRight] = ClampPoint(frameBounds.TopRight, visible);
        transformHandles[ObjectHandle.BottomRight] = ClampPoint(frameBounds.BottomRight, visible);
        transformHandles[ObjectHandle.BottomLeft] = ClampPoint(frameBounds.BottomLeft, visible);
        var rotation = ClampPoint(new Point(frameBounds.X + frameBounds.Width / 2, frameBounds.Top - 28 / zoom), visible);
        // At the top edge put the rotation target inside the image, below the top
        // handles. The pivot still stays at the original object's center.
        if (Math.Abs(rotation.Y - transformHandles[ObjectHandle.TopLeft].Y) < 18 / zoom)
            rotation = ClampPoint(new Point(rotation.X, transformHandles[ObjectHandle.TopLeft].Y + 28 / zoom), visible);
        transformHandles[ObjectHandle.Rotate] = rotation;
        var stem = new System.Windows.Shapes.Line { X1 = rotation.X, Y1 = rotation.Y, X2 = rotation.X,
            Y2 = Math.Clamp(frameBounds.Top, visible.Top, visible.Bottom), Stroke = Theme.Accent, StrokeThickness = 1 / zoom, IsHitTestVisible = false };
        selectionLayer.Children.Add(stem);
        foreach (var (kind, point) in transformHandles) {
            var target = new Border { Width = 18 / zoom, Height = 18 / zoom, Background = Brushes.Transparent,
                Cursor = kind == ObjectHandle.Rotate ? Cursors.Hand : kind is ObjectHandle.TopLeft or ObjectHandle.BottomRight ? Cursors.SizeNWSE : Cursors.SizeNESW };
            target.MouseLeftButtonDown += (_, e) => {
                if (!ObjectTransformsAvailable || viewport.SpaceHeld || viewport.PanMode || Drawing) return;
                var point = e.GetPosition(canvas);
                if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) BeginStroke(point, true);
                else StartTransform(point, kind);
                viewport.Focus(); if (Drawing) canvas.CaptureMouse(); e.Handled = true;
            };
            Canvas.SetLeft(target, point.X - 9 / zoom); Canvas.SetTop(target, point.Y - 9 / zoom); selectionLayer.Children.Add(target);
            System.Windows.Shapes.Shape handle = kind == ObjectHandle.Rotate ? new System.Windows.Shapes.Ellipse() : new System.Windows.Shapes.Rectangle();
            double size = kind == ObjectHandle.Rotate ? 12 : 10;
            handle.Width = handle.Height = size / zoom; handle.Stroke = Theme.Accent; handle.Fill = Theme.ControlSurface;
            handle.StrokeThickness = 1.5 / zoom; handle.IsHitTestVisible = false;
            System.Windows.Automation.AutomationProperties.SetName(handle, "对象手柄 " + kind);
            Canvas.SetLeft(handle, point.X - size / 2 / zoom); Canvas.SetTop(handle, point.Y - size / 2 / zoom); selectionLayer.Children.Add(handle);
        }
        if (selectionStart != null) return;
        var actionsArea = ViewportArea(10 / zoom);
        static Button ObjectButton(string label, string tip, Action action)
        {
            var button = new Button { Content = label, Width = 48 };
            ToolbarVisual.Hint(button, tip);
            button.Click += (_, e) => { action(); e.Handled = true; };
            return button;
        }
        var actions = FloatingBar(
            ObjectButton("复制", "复制标注 · 立即创建一份偏移副本 · Ctrl+D", DuplicateSelection),
            ObjectButton("删除", "删除标注 · Delete", DeleteSelection),
            ObjectButton("完成", "取消选择 · Esc", ClearSelection));
        actions.RenderTransform = new ScaleTransform(1 / zoom, 1 / zoom);
        actions.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var actionSize = actions.DesiredSize;
        var y = frameBounds.Bottom + 14 / zoom;
        if (y + actionSize.Height / zoom > actionsArea.Bottom) y = frameBounds.Top - (actionSize.Height + 14) / zoom;
        Canvas.SetLeft(actions, Math.Clamp(frameBounds.Left, actionsArea.Left, Math.Max(actionsArea.Left, actionsArea.Right - actionSize.Width / zoom)));
        Canvas.SetTop(actions, Math.Clamp(y, actionsArea.Top, Math.Max(actionsArea.Top, actionsArea.Bottom - actionSize.Height / zoom)));
        selectionLayer.Children.Add(actions);
    }
    bool TryBeginTransform(Point point)
    {
        if (!ObjectTransformsAvailable || editingText != null || !HasSelection) return false;
        var radius = 9 / viewport.Zoom;
        foreach (var handle in transformHandles.Reverse()) {
            if ((point - handle.Value).Length > radius) continue;
            StartTransform(point, handle.Key); return true;
        }
        return false;
    }
    void UpdateObjectCursor(Point point)
    {
        if (tool == "裁剪" && !viewport.SpaceHeld) { canvas.Cursor = CropCursor(point); return; }
        if (!ObjectTransformsAvailable || viewport.SpaceHeld || viewport.PanMode) { canvas.Cursor = null; return; }
        if (editingText != null) { canvas.Cursor = null; return; }
        ObjectHandle? hover = transformHandle;
        if (hover == null) {
            var radius = 9 / viewport.Zoom;
            foreach (var handle in transformHandles.Reverse()) if ((point - handle.Value).Length <= radius) { hover = handle.Key; break; }
        }
        canvas.Cursor = hover switch {
            ObjectHandle.TopLeft or ObjectHandle.BottomRight => Cursors.SizeNWSE,
            ObjectHandle.TopRight or ObjectHandle.BottomLeft => Cursors.SizeNESW,
            ObjectHandle.Rotate => Cursors.Hand,
            _ => selectionStart != null || HasSelection && SelectedBounds.Contains(point) ? Cursors.SizeAll : null
        };
    }
    void StartTransform(Point point, ObjectHandle? handle)
    {
        selectionStart = point; transformHandle = handle; transformBounds = SelectedBounds;
        shapeBefore = shapes.FirstOrDefault(s => s.Id == selectedShape); textBefore = texts.FirstOrDefault(t => t.Id == selectedText);
    }
    void ApplyTransform(Point point, bool constrain)
    {
        if (selectionStart is not Point origin || transformHandle is not ObjectHandle handle || transformBounds.IsEmpty
            || !double.IsFinite(point.X) || !double.IsFinite(point.Y)) return;
        var (matrix, result) = TransformObject(transformBounds, handle, origin, point, constrain, textBefore);
        if (shapeBefore != null) {
            var index = shapes.FindIndex(s => s.Id == shapeBefore.Id);
            if (index >= 0) shapes[index] = matrix.IsIdentity ? shapeBefore : shapeBefore.Apply(new MatrixTransform(matrix));
            RebuildShapeViews();
        }
        if (result != null) {
            var index = texts.FindIndex(t => t.Id == result.Id);
            if (index < 0) return;
            texts[index] = result;
            ApplyTextView(result); ReadTextStyle(result); SyncTextProperties(); UpdateSelectionView();
        }
    }

    internal static (Matrix matrix, TextAnnotation? text) TransformObject(Rect transformBounds, ObjectHandle handle,
        Point origin, Point point, bool constrain, TextAnnotation? textBefore)
    {
        var matrix = Matrix.Identity;
        double factor = 1, angle = 0;
        if (handle == ObjectHandle.Rotate) {
            var center = new Point(transformBounds.X + transformBounds.Width / 2, transformBounds.Y + transformBounds.Height / 2);
            if ((point - center).Length < 1e-6 || (origin - center).Length < 1e-6) return (matrix, textBefore);
            angle = (Math.Atan2(point.Y - center.Y, point.X - center.X) - Math.Atan2(origin.Y - center.Y, origin.X - center.X)) * 180 / Math.PI;
            if (constrain) angle = Math.Round(angle / 15) * 15;
            matrix.RotateAt(angle, center.X, center.Y);
        } else {
            bool left = handle is ObjectHandle.TopLeft or ObjectHandle.BottomLeft;
            bool top = handle is ObjectHandle.TopLeft or ObjectHandle.TopRight;
            var anchor = new Point(left ? transformBounds.Right : transformBounds.Left, top ? transformBounds.Bottom : transformBounds.Top);
            var delta = point - origin;
            var sx = Math.Clamp(1 + delta.X * (left ? -1 : 1) / Math.Max(1, transformBounds.Width), .02, 100);
            var sy = Math.Clamp(1 + delta.Y * (top ? -1 : 1) / Math.Max(1, transformBounds.Height), .02, 100);
            if (constrain || textBefore != null) {
                factor = Math.Abs(sx - 1) >= Math.Abs(sy - 1) ? sx : sy;
                if (textBefore != null) factor = Math.Clamp(textBefore.FontSize * factor, 6, 512) / textBefore.FontSize;
                sx = sy = factor;
            }
            matrix.ScaleAt(sx, sy, anchor.X, anchor.Y);
        }
        if (textBefore == null || matrix.IsIdentity) return (matrix, textBefore);
        var position = matrix.Transform(new Point(textBefore.X, textBefore.Y));
        var result = textBefore with { X = position.X, Y = position.Y, FontSize = textBefore.FontSize * factor, Angle = textBefore.Angle + angle };
        if (handle != ObjectHandle.Rotate) {
            // Native TextBox padding/minimum width do not scale with the font.
            // Re-anchor the opposite corner after measuring the actual layout.
            var actual = TextBounds(result);
            bool left = handle is ObjectHandle.TopLeft or ObjectHandle.BottomLeft, top = handle is ObjectHandle.TopLeft or ObjectHandle.TopRight;
            result = result with { X = result.X + (left ? transformBounds.Right - actual.Right : transformBounds.Left - actual.Left),
                Y = result.Y + (top ? transformBounds.Bottom - actual.Bottom : transformBounds.Top - actual.Top) };
        }
        return (matrix, result);
    }
}
