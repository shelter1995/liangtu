namespace Liangtu;

// Material detail is painted behind controls, never into the user's image canvas.
internal sealed class MaterialPanel : Border
{
    internal DrawingGroup CaptureChrome()
    {
        // Border.OnRender and this panel's OnRender draw only their own chrome,
        // never child controls or the photograph. No live property is changed.
        var drawing=new DrawingGroup();using(var dc=drawing.Open()) OnRender(dc);
        var snapshot=drawing.CloneCurrentValue();if(snapshot.CanFreeze)snapshot.Freeze();return snapshot;
    }
    static readonly Pen glint = TopEdge();
    static Pen TopEdge()
    {
        var pen = new Pen(Theme.Brush("#22FFFFFF"), 1);
        pen.Freeze();
        return pen;
    }
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        var w=ActualWidth; var h=ActualHeight;
        if(w<4 || h<4 || SystemParameters.HighContrast) return;
        var p=Theme.Current;
        if (p.Id is "sky" or "night") {
            var inset = CornerRadius.TopLeft + 1;
            if (w > 2 * inset) dc.DrawLine(glint, new(inset,1.5), new(w-inset,1.5));
            return;
        }
        dc.PushClip(new RectangleGeometry(new Rect(1,1,w-2,h-2),CornerRadius.TopLeft,CornerRadius.TopLeft));
        var texture = TryFindResource("ThemeSurfaceTexture") as Brush;
        if (texture != null) {
            dc.PushOpacity(TextureOpacity(p));
            dc.DrawRectangle(texture, null, new Rect(1,1,w-2,h-2));
            dc.Pop();
        }
        if(p.Id=="linen") {
            dc.DrawRoundedRectangle(null,new Pen(Theme.Brush("#BFFFFFF9"),1),new Rect(1.5,1.5,w-3,h-3),Math.Max(0,CornerRadius.TopLeft-1),Math.Max(0,CornerRadius.TopLeft-1));
            if(w>20 && h>8) dc.DrawLine(new Pen(Theme.Brush("#22A17F5B"),.8),new(10,h-1.5),new(w-10,h-1.5));
        } else if(p.Id=="darkroom") {
            dc.DrawLine(new Pen(Theme.Token("FrameEdge"),.6),new(1,1),new(w-1,1));
            foreach(var x in new[]{5d,w-5}) dc.DrawEllipse(Theme.Muted,null,new(x,5),.8,.8);
        } else if(p.Id=="porcelain") {
            dc.DrawLine(new Pen(Theme.Token("BasketHighlight"),1),new(5,2),new(w-5,2));
            dc.DrawLine(new Pen(Theme.Token("Selection"),1),new(5,h-2),new(w-5,h-2));
        } else if(p.Id=="color-play") {
            dc.DrawRoundedRectangle(null,new Pen(Theme.Brush("#F2FFFFFF"),1),new Rect(1.5,1.5,w-3,h-3),Math.Max(0,CornerRadius.TopLeft-1),Math.Max(0,CornerRadius.TopLeft-1));
            if(w>24 && h>8) dc.DrawLine(new Pen(Theme.Brush("#203C526C"),.65),new(12,h-1.5),new(w-12,h-1.5));
        } else if (w > 24 && h > 12) {
            switch (p.Material) {
                case "walnut":
                    dc.DrawLine(new Pen(Theme.Brush("#88C69755"), .7), new(8,2), new(w-8,2));
                    dc.DrawLine(new Pen(Theme.Brush("#60361E0F"), 1), new(8,h-2), new(w-8,h-2));
                    break;
                case "celadon":
                    var radius = Math.Max(0, CornerRadius.TopLeft-2);
                    dc.DrawRoundedRectangle(null, new Pen(Theme.Brush("#90C3DDCE"), .8), new Rect(2,2,w-4,h-4), radius, radius);
                    break;
                case "cyanotype":
                    var guide = new Pen(Theme.Brush("#907CC4FA"), .7);
                    foreach (var x in new[] { 3d,w-3 }) foreach (var y in new[] { 3d,h-3 }) {
                        dc.DrawLine(guide, new(x,y), new(x+(x==3 ? 6 : -6),y));
                        dc.DrawLine(guide, new(x,y), new(x,y+(y==3 ? 3 : -3)));
                    }
                    break;
                case "postal":
                    dc.DrawLine(new Pen(Theme.Brush("#E0FFFDF3"), 1), new(8,2), new(w-8,2));
                    dc.DrawLine(new Pen(Theme.Brush("#50AB7953"), .75), new(8,h-2), new(w-8,h-2));
                    break;
            }
        }
        dc.Pop();
    }

    internal static double TextureOpacity(ThemeProfile p) => p.Id switch {
        "sky" or "night" => 0, "linen" => .08, "color-play" => .05, _ => p.Dark ? .07 : .06
    };
}
