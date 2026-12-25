namespace Liangtu;

// Shares the resting card's frame renderer and keeps photograph pixels separate
// from its mat. The retained drawing is reused throughout the Bezier flight.
internal sealed class ArrivalPhotoVisual : FrameworkElement
{
    readonly BitmapSource bitmap;
    readonly int variant;
    readonly VisualCollection layers;
    readonly DrawingVisual shadow = new(), mat = new(), panel = new(), controls = new(), photo = new(), edge = new();
    readonly MatrixTransform shadowMap = new(), matMap = new(), panelMap = new();
    readonly RectangleGeometry photoClip = new(), matClip = new();
    ThemeProfile? profile;
    Size imageSize;
    bool highContrast;
    FrameMorph? morph;
    protected override int VisualChildrenCount => layers?.Count ?? 0;
    protected override Visual GetVisualChild(int index) => layers[index];
    internal Rect ImageBounds { get; private set; }
    internal Rect CurrentFrameBounds { get; private set; }
    internal FrameAppearanceState? Appearance { get; private set; }
    internal int DrawingBuildCount { get; private set; }
    internal ArrivalPhotoVisual(BitmapSource bitmap, int variant)
    {
        this.bitmap=bitmap;this.variant=variant;
        layers = new VisualCollection(this) { shadow, mat, panel, controls, photo, edge };
        IsHitTestVisible = false;
        shadow.Transform = shadowMap;
        mat.Transform = matMap;
        panel.Transform = controls.Transform = panelMap;
        photo.Clip = photoClip;
        RenderOptions.SetBitmapScalingMode(photo, BitmapScalingMode.HighQuality);
    }

    internal void Configure(ThemeProfile theme, Size size)
    {
        if (profile == theme && imageSize == size && highContrast == SystemParameters.HighContrast) return;
        profile = theme;
        imageSize = size;
        highContrast = SystemParameters.HighContrast;
        var inset = theme.PhotoMat;
        ImageBounds = new Rect(inset.Left, inset.Top, size.Width, size.Height);
        Width = size.Width + inset.Left + inset.Right;
        Height = size.Height + inset.Top + inset.Bottom;
        CurrentFrameBounds = new Rect(0,0,Width,Height);
        var radius = Math.Min(theme.FrameRadius, Math.Min(Width,Height)/2);
        using (var dc = shadow.RenderOpen())
            dc.DrawRoundedRectangle(Brushes.Black, null, CurrentFrameBounds, radius, radius);
        using (var dc = mat.RenderOpen()) {
            // The linen sprite's feathered edge grows with a retained transform.
            // Keep paper under the grain so it cannot expose the desktop.
            if (theme.Id == "linen" && !highContrast)
                dc.DrawRoundedRectangle(ThemeArtwork.Color(theme,"FrameFill"),null,CurrentFrameBounds,radius,radius);
            GlassBorder.DrawFrame(dc, theme, CurrentFrameBounds, radius, variant);
        }
        using (var dc = photo.RenderOpen()) dc.DrawImage(bitmap, ImageBounds);
        photoClip.Rect = ImageBounds;
        photoClip.RadiusX = photoClip.RadiusY = theme.PhotoImageRadius;
        var outline = ImageBounds;
        outline.Inflate(-.25,-.25);
        var corner = Math.Max(0,theme.PhotoImageRadius-.25);
        using (var dc = edge.RenderOpen())
            dc.DrawRoundedRectangle(null, new Pen(Theme.Token("FrameEdge"),.5), outline, corner, corner);
        UpdateShadow(theme.ShadowOpacity, 2, 2, 3);
        DrawingBuildCount++;
    }

    internal void SetMorph(FrameMorph transition)
    {
        morph = transition;
        UpdatePin(transition.Pin);
    }
    internal void UpdatePin(PinAppearance pin)
    {
        morph?.UpdatePin(pin);
        using (var dc = panel.RenderOpen()) dc.DrawDrawing(pin.Body);
        using (var dc = controls.RenderOpen()) dc.DrawDrawing(pin.Controls);
    }
    static Matrix Fit(Rect target, double width, double height) =>
        new(target.Width / width, 0, 0, target.Height / height, target.X, target.Y);

    void UpdateShadow(double opacity, double dx, double dy, double depth)
    {
        shadow.Opacity = highContrast ? 0 : opacity * .65;
        var bounds = CurrentFrameBounds;
        bounds.Inflate(dx,dy);
        bounds.Offset(0,depth);
        shadowMap.Matrix = Fit(bounds, Width, Height);
    }

    internal Rect FrameAt(ArrivalPose pose, double progress)
    {
        if (morph == null) return new Rect(0,0,Width,Height);
        var inset = morph.At(profile!,progress).Insets;
        return FrameRect(pose,inset);
    }
    Rect FrameRect(ArrivalPose pose, Thickness inset)
    {
        var sx = Math.Max(.001,pose.XAxis.Length/imageSize.Width);
        var sy = Math.Max(.001,pose.YAxis.Length/imageSize.Height);
        return new Rect(ImageBounds.Left-inset.Left/sx, ImageBounds.Top-inset.Top/sy,
            ImageBounds.Width+(inset.Left+inset.Right)/sx, ImageBounds.Height+(inset.Top+inset.Bottom)/sy);
    }
    internal void SetPose(ArrivalPose pose,double progress)
    {
        if (morph == null) return;
        var mode = progress is > 0 and < 1 ? BitmapScalingMode.Linear : BitmapScalingMode.HighQuality;
        if (RenderOptions.GetBitmapScalingMode(photo) != mode) RenderOptions.SetBitmapScalingMode(photo, mode);
        var sx = Math.Max(.001,pose.XAxis.Length/imageSize.Width);
        var sy = Math.Max(.001,pose.YAxis.Length/imageSize.Height);
        var state = morph.At(profile!,progress);
        Appearance = state;
        var rect = FrameRect(pose,state.Insets);
        CurrentFrameBounds = rect;
        UpdateShadow(state.ShadowOpacity, state.ShadowBlur/(4*sx), state.ShadowBlur/(4*sy), state.ShadowDepth/sy);

        // Retain the material behind the incoming panel until it covers the
        // entire mat. The separate, fully opaque photo never participates in the blend.
        matMap.Matrix = Fit(rect, Width, Height);
        mat.Opacity = state.PinWeight == 1 ? 0 : 1;
        if (state.PinWeight is > 0 and < 1) {
            matClip.Rect = new Rect(0,0,Width,Height);
            matClip.RadiusX = state.Radius / (sx * matMap.Matrix.M11);
            matClip.RadiusY = state.Radius / (sy * matMap.Matrix.M22);
            mat.Clip = matClip;
        } else mat.Clip = null;
        panelMap.Matrix = Fit(rect, morph.Pin.Size.Width, morph.Pin.Size.Height);
        panel.Opacity = state.PinWeight;
        controls.Opacity = state.Controls;
        photoClip.RadiusX = state.ImageRadius / sx;
        photoClip.RadiusY = state.ImageRadius / sy;
        edge.Opacity = (1 - state.PinWeight) * Math.Min(1, morph.LineScaleX / sx);
    }
}

internal readonly record struct ArrivalPose(Point Origin, Vector XAxis, Vector YAxis)
{
    internal static Matrix WindowToScreen(Window window)
    {
        var matrix=PresentationSource.FromVisual(window)?.CompositionTarget?.TransformToDevice??Matrix.Identity;
        var origin=window.PointToScreen(new Point());matrix.OffsetX+=origin.X;matrix.OffsetY+=origin.Y;return matrix;
    }
    internal static ArrivalPose FromRect(Rect rect)=>new(rect.TopLeft,new Vector(rect.Width,0),new Vector(0,rect.Height));
    internal Point Center=>Origin+(XAxis+YAxis)/2;
    internal Rect Bounds { get { var rect=new Rect(Origin,Origin+XAxis);rect.Union(Origin+YAxis);rect.Union(Origin+XAxis+YAxis);return rect; } }
    internal Matrix Map(Rect image)
    {
        var x=XAxis/image.Width;var y=YAxis/image.Height;
        return new Matrix(x.X,x.Y,y.X,y.Y,Origin.X-x.X*image.X-y.X*image.Y,Origin.Y-x.Y*image.X-y.Y*image.Y);
    }
    internal static ArrivalPose Travel(Rect from,ArrivalPose to,double progress)
    {
        if(progress<=0)return FromRect(from);if(progress>=1)return to;
        var t=MotionCurve.Ease(progress);var width=to.XAxis.Length;var height=to.YAxis.Length;
        var rect=MediaTransferVisual.Travel(from,new Rect(to.Center.X-width/2,to.Center.Y-height/2,width,height),progress);
        var angle=Math.Atan2(to.XAxis.Y,to.XAxis.X)*t;
        var x=new Vector(Math.Cos(angle)*rect.Width,Math.Sin(angle)*rect.Width);
        var y=new Vector(-Math.Sin(angle)*rect.Height,Math.Cos(angle)*rect.Height);
        var center=new Point(rect.X+rect.Width/2,rect.Y+rect.Height/2);
        return new ArrivalPose(center-(x+y)/2,x,y);
    }
    internal static ArrivalPose Travel(ArrivalPose from,ArrivalPose to,double progress)
    {
        if(progress<=0)return from;if(progress>=1)return to;
        var start=new Rect(from.Center.X-from.XAxis.Length/2,from.Center.Y-from.YAxis.Length/2,from.XAxis.Length,from.YAxis.Length);
        var end=new Rect(to.Center.X-to.XAxis.Length/2,to.Center.Y-to.YAxis.Length/2,to.XAxis.Length,to.YAxis.Length);
        var rect=MediaTransferVisual.Travel(start,end,progress);var t=MotionCurve.Ease(progress);
        var angle=Math.Atan2(from.XAxis.Y,from.XAxis.X)+(Math.Atan2(to.XAxis.Y,to.XAxis.X)-Math.Atan2(from.XAxis.Y,from.XAxis.X))*t;
        var x=new Vector(Math.Cos(angle)*rect.Width,Math.Sin(angle)*rect.Width);var y=new Vector(-Math.Sin(angle)*rect.Height,Math.Cos(angle)*rect.Height);
        return new ArrivalPose(new Point(rect.X+rect.Width/2,rect.Y+rect.Height/2)-(x+y)/2,x,y);
    }
}
