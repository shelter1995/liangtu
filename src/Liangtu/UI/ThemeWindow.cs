using System.Windows.Controls.Primitives;
namespace Liangtu;

internal sealed class ThemeWindow : Window
{
    readonly Dictionary<string, (Border face, Border badge)> choices = new();
    readonly TextBlock selected;
    readonly CheckBox follow;
    internal readonly List<Button> ThemeButtons = new();
    internal ScrollViewer ThemeScroll { get; }
    public ThemeWindow(App app)
    {
        Title = "外观主题 · 晾图"; Width = 980; Height = 740; MinWidth = 760; MinHeight = 470; Theme.WindowStyle(this);
        var root = new DockPanel { Margin = new Thickness(20) }; Content = root;
        var heading = new StackPanel { Margin = new Thickness(0, 0, 0, 16) }; heading.Children.Add(Theme.Heading("选择一套完整的外观"));
        heading.Children.Add(Theme.Text("绳子、夹子、篮子、窗口图标和托盘图标一起变化。", 12, Theme.Muted)); DockPanel.SetDock(heading, Dock.Top); root.Children.Add(heading);
        var footer = new StackPanel { Margin = new Thickness(0, 20, 0, 0) };
        follow = new CheckBox { Content = "跟随 Windows 深浅色，自动使用晴空或夜航", Margin = new Thickness(0, 0, 0, 10), Foreground = Theme.Ink };
        follow.Click += (_, _) => app.SetTheme(follow.IsChecked == true ? "system" : Theme.Current.Id);
        selected = Theme.Text("", 12, Theme.Muted); footer.Children.Add(follow); footer.Children.Add(selected);
        var export=Theme.Button("导出当前主题图标…",()=>{
            var dialog=new Microsoft.Win32.SaveFileDialog { Title="导出主题图标",FileName="晾图-"+Theme.Current.Name+".ico",DefaultExt=".ico",Filter="Windows 图标|*.ico",AddExtension=true };
            if(dialog.ShowDialog(this)!=true)return;
            try{File.WriteAllBytes(dialog.FileName,ThemeIcons.AppIco(Theme.Current));}catch(Exception error){MessageBox.Show(this,"无法导出图标："+error.Message,"晾图");}
        });export.HorizontalAlignment=HorizontalAlignment.Left;export.Margin=new Thickness(0,8,0,0);export.ToolTip="窗口和托盘会自动切换；导出的图标可用于桌面快捷方式。";footer.Children.Add(export);
        DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        var grid = new UniformGrid { Columns = 2 };
        var cardTemplate = (ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
            <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
                <Grid Background="Transparent">
                    <ContentPresenter x:Name="content"/>
                    <Border x:Name="focus" Margin="1" CornerRadius="14" BorderThickness="2" IsHitTestVisible="False"/>
                </Grid>
                <ControlTemplate.Triggers>
                    <Trigger Property="IsMouseOver" Value="True">
                        <Setter Property="Background" Value="{DynamicResource Hover}"/>
                    </Trigger>
                    <Trigger Property="IsPressed" Value="True">
                        <Setter Property="Background" Value="{DynamicResource Selection}"/>
                        <Setter TargetName="content" Property="Opacity" Value=".82"/>
                    </Trigger>
                    <Trigger Property="IsKeyboardFocused" Value="True">
                        <Setter TargetName="focus" Property="BorderBrush" Value="{DynamicResource Ink}"/>
                    </Trigger>
                </ControlTemplate.Triggers>
            </ControlTemplate>
            """);
        KeyboardNavigation.SetDirectionalNavigation(grid, KeyboardNavigationMode.Contained);
        var cardStyle = new Style(typeof(Button));
        cardStyle.Setters.Add(new Setter(BackgroundProperty, Theme.ControlSurface));
        foreach (var profile in ThemeProfiles.All) {
            var stack = new StackPanel();
            var outline = new SolidColorBrush(profile.Color("Outline"));
            var scene = new ThemeScene(profile);
            var preview = new Viewbox { Child = scene, Height = 178, HorizontalAlignment = HorizontalAlignment.Stretch };
            var frame = new Border { Child = preview, BorderBrush = outline, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9), Background = new SolidColorBrush(profile.Color("WindowSurface")) };
            frame.SizeChanged += (_, _) => {
                var width = Math.Max(0, frame.ActualWidth - 2);
                scene.Width = Math.Max(310, width * scene.Height / preview.Height);
                preview.Clip = new RectangleGeometry(new Rect(0, 0, width, preview.Height), 8, 8);
            };
            stack.Children.Add(frame);
            var label = new StackPanel { Orientation=Orientation.Horizontal,Margin=new Thickness(0,10,0,5) };
            label.Children.Add(new Image { Source=ThemeIcons.AppImage(profile),Width=32,Height=32,Margin=new Thickness(0,0,10,0) });
            var title=Theme.Text(profile.Name,16);title.VerticalAlignment=VerticalAlignment.Center;label.Children.Add(title);
            var badge = new Border { Background = Theme.Token("Selection"), CornerRadius = new CornerRadius(12),
                Padding = new Thickness(9,3,9,3), Margin = new Thickness(10,0,0,0), VerticalAlignment = VerticalAlignment.Center,
                Child = Theme.Text("当前使用", 11, Theme.Token("SelectionInk")) };
            label.Children.Add(badge); stack.Children.Add(label);
            stack.Children.Add(Theme.Text(profile.Description, 12, Theme.Muted));
            var palette = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
            var swatchEdge = profile.Dark ? new SolidColorBrush(Color.FromArgb(92, 255, 255, 255)) : outline;
            foreach (var key in new[] { "WindowSurface", "ControlSurface", "Selection", "Accent", "PegFace", "BasketFill" })
                palette.Children.Add(new Border { Width = 26, Height = 10, Background = new SolidColorBrush(profile.Color(key)),
                    BorderBrush = swatchEdge, BorderThickness = new Thickness(.75), Margin = new Thickness(0, 0, 5, 0), CornerRadius = new CornerRadius(4) });
            stack.Children.Add(palette);
            var face = new Border { Child = stack, Background = Theme.ControlSurface, Padding = new Thickness(14), CornerRadius = new CornerRadius(profile.ControlRadius), BorderThickness = new Thickness(1), BorderBrush = Theme.Outline, Margin = new Thickness(5) };
            var button = new Button { Content = face, Style = cardStyle, Template = cardTemplate, FocusVisualStyle = null,
                Cursor = Cursors.Hand, HorizontalContentAlignment = HorizontalAlignment.Stretch };
            face.SetBinding(BackgroundProperty, new System.Windows.Data.Binding("Background") { Source = button });
            System.Windows.Automation.AutomationProperties.SetName(button, "使用" + profile.Name + "主题"); button.Click += (_, _) => app.SetTheme(profile.Id);
            button.GotKeyboardFocus += (_, _) => button.BringIntoView();
            choices[profile.Id] = (face, badge); grid.Children.Add(button);
            ThemeButtons.Add(button);
        }
        ThemeScroll = new ScrollViewer { Content = grid, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        root.Children.Add(ThemeScroll);
        grid.PreviewKeyDown += (_, e) => {
            var index = ThemeButtons.FindIndex(b=>b.IsKeyboardFocusWithin); if(index<0) return;
            var next = NavigationTarget(index, e.Key);
            if (next == null) return;
            next.Focus(); next.BringIntoView(); e.Handled=true;
        };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        Theme.Changed += RefreshSelection;
        Closed += (_, _) => Theme.Changed -= RefreshSelection;
        RefreshSelection();
    }
    internal Button? NavigationTarget(int index, Key key)
    {
        var last = ThemeButtons.Count - 1;
        int? next = key switch {
            Key.Left => index-1, Key.Right => index+1, Key.Up => index-2, Key.Down => index+2,
            Key.Home => 0, Key.End => last, _ => null
        };
        return next.HasValue ? ThemeButtons[Math.Clamp(next.Value, 0, last)] : null;
    }
    void RefreshSelection()
    {
        follow.IsChecked = Theme.SelectedId == "system";
        foreach (var (id, (face, badge)) in choices) {
            var active = id == Theme.Current.Id;
            face.BorderBrush = active ? Theme.Accent : Theme.Outline;
            face.BorderThickness = new Thickness(active ? 2 : 1);
            face.Padding = new Thickness(active ? 13 : 14);
            badge.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        }
        selected.Text = "当前：" + Theme.Current.Name + "。切换主题不会清除正在编辑的标注。";
    }
}

internal sealed class ThemeScene : Canvas
{
    readonly ThemeProfile profile;
    public ThemeScene(ThemeProfile profile)
    {
        this.profile = profile; Width = 310; Height = 224; ClipToBounds = true;
        Background = new SolidColorBrush(profile.Color("WindowSurface"));
        for(int i=0;i<2;i++) {
            var index = i;
            void AddPeg(PegLayer layer)
            {
                var peg = new ClothesPegVisual { Palette=profile, Variant=i, Width=19, Height=30, Layer=layer };
                SetLeft(peg,48+i*95); SetTop(peg,12); Children.Add(peg);
                SizeChanged += (_, _) => SetLeft(peg, 48 + index * 95 + (ActualWidth - 310) * (index + 1) / 3);
            }
            AddPeg(PegLayer.Back);
            var photo = new ThemeFramePreview(profile) { Variant=i, Width=82, Height=66, RenderTransform=new RotateTransform(i==0?-3:3,41,0) };
            SetLeft(photo,15+i*95); SetTop(photo,32); Children.Add(photo);
            SizeChanged += (_, _) => SetLeft(photo, 15 + index * 95 + (ActualWidth - 310) * (index + 1) / 3);
            AddPeg(PegLayer.Front);
        }
        var basket=new BasketVisual { Palette=profile, Width=profile.BasketArtWidth, Height=profile.BasketArtHeight };
        SetLeft(basket,306-basket.Width); SetTop(basket,12); Children.Add(basket);
        SizeChanged += (_, _) => SetLeft(basket, ActualWidth - 4 - basket.Width);
    }
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc); Brush B(string k)=>new SolidColorBrush(profile.Color(k));
        ThemeArtwork.Rope(dc,Geometry.Parse(FormattableString.Invariant($"M0,13 Q{ActualWidth / 2},32 {ActualWidth},13")),profile);
        dc.PushTransform(new TranslateTransform(0,26));
        var box=new Rect(12,114,ActualWidth - 24,77); var r=profile.ControlRadius;
        dc.DrawRoundedRectangle(B("ControlSurface"),new Pen(B("Outline"),1),box,r,r);
        if (!SystemParameters.HighContrast && MaterialPanel.TextureOpacity(profile)>0 && RasterThemeArt.Has(profile)) {
            dc.PushOpacity(MaterialPanel.TextureOpacity(profile));
            dc.DrawRoundedRectangle(RasterThemeArt.Surface(profile.Id),null,box,r,r);
            dc.Pop();
        }
        if(profile.Id=="color-play") {
            dc.DrawRoundedRectangle(B("ControlSurface"),new Pen(B("Outline"),.7),new Rect(18,121,27,62),7,7);
            for(int i=0;i<4;i++) dc.DrawRoundedRectangle(i==1?B("Selection"):null,new Pen(B("Muted"),.65),new Rect(26,126+i*13,10,9),2,2);
            dc.DrawRoundedRectangle(B("CanvasSurface"),null,new Rect(53,123,ActualWidth - 75,57),8,8);
        } else {
            for(int i=0;i<7;i++) dc.DrawRoundedRectangle(i==1?B("Selection"):null,new Pen(B(i==1?"Accent":"Muted"),.85),new Rect(24+i*22,124,12,12),profile.ToolRadius/2,profile.ToolRadius/2);
            if(profile.Id=="darkroom") dc.DrawLine(new Pen(B("Accent"),2),new(45,140),new(59,140));
            if(profile.Id=="linen") for(int i=0;i<7;i++) dc.DrawLine(new Pen(B("Muted"),.6),new(25+i*22,139),new(34+i*22,139));
            dc.DrawRoundedRectangle(B("CanvasSurface"),null,new Rect(23,146,ActualWidth - 46,34),profile.ToolRadius,profile.ToolRadius);
        }
        if(profile.Id=="linen") {
            dc.PushOpacity(.3); for(int x=24;x<ActualWidth-24;x+=5) dc.DrawLine(new Pen(B("Outline"),.4),new(x,146),new(x,180)); dc.Pop();
        }
        var selection=new Rect(ActualWidth / 2 - 37,153,74,21);
        dc.DrawRectangle(null,new Pen(B("Accent"),1){DashStyle=new DashStyle(new[]{3d,2d},0)},selection);
        foreach(var pt in new[]{selection.TopLeft,selection.TopRight,selection.BottomLeft,selection.BottomRight}) dc.DrawRectangle(B("ControlSurface"),new Pen(B("Accent"),1),new Rect(pt.X-2,pt.Y-2,4,4));
        dc.Pop();
    }
}

internal sealed class ThemeFramePreview : FrameworkElement
{
    readonly ThemeProfile profile;
    public int Variant { get; init; }
    public ThemeFramePreview(ThemeProfile profile) => this.profile=profile;
    protected override void OnRender(DrawingContext dc)
    {
        Brush B(string k)=>new SolidColorBrush(profile.Color(k));
        ThemeArtwork.Frame(dc,profile,new Rect(RenderSize),profile.FrameRadius,Variant);
        var mat=profile.PhotoMat; var inset=profile.Id=="color-play"?1:.65; var photo=new Rect(mat.Left*inset,mat.Top*inset,Math.Max(1,ActualWidth-(mat.Left+mat.Right)*inset),Math.Max(1,ActualHeight-(mat.Top+mat.Bottom)*inset));
        var imageRadius=profile.PhotoImageRadius*inset;
        dc.DrawRoundedRectangle(B("CanvasSurface"),null,photo,imageRadius,imageRadius);
        dc.PushClip(new RectangleGeometry(photo,imageRadius,imageRadius));
        var landscape=Geometry.Parse("M0,60 L25,20 L44,43 L58,30 L85,65 Z");
        dc.PushOpacity(.6); dc.DrawGeometry(B("Accent"),null,landscape); dc.Pop();
        dc.DrawEllipse(B("BasketStrap"),null,new Point(62,17),5,5); dc.Pop();
    }
}

