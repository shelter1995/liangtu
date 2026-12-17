using System.ComponentModel;
using System.Threading;
using System.Windows.Data;
using System.Windows.Controls.Primitives;
namespace Liangtu;

public sealed class BasketWindow : Window
{
    readonly App app;
    readonly ListBox list = new() { SelectionMode = SelectionMode.Extended, BorderThickness = new Thickness(0) };
    readonly Image preview = new() { Stretch = Stretch.Uniform, Margin = new Thickness(20) };
    readonly TextBox search = new() { MinWidth = 160, Height = 32, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(8, 0, 8, 0) };
    readonly TextBlock status = Theme.Text("", 12, Theme.Muted), details = Theme.Text("", 12, Theme.Muted), empty = Theme.Text("", 14, Theme.Muted);
    readonly TextBlock headingTitle = Theme.Text("图片篮子", 24);
    readonly Button mount, takeDown, delete, pin, copy, save, open;
    readonly CheckBox auto = new() { Content = "自动挂上新截图", VerticalAlignment = VerticalAlignment.Center };
    readonly RadioButton all = new() { Content = "全部", GroupName = "BasketFilter", IsChecked = true }, pending = new() { Content = "待挂", GroupName = "BasketFilter" };
    bool refreshing, closed;
    readonly PreviewDecoder decoder = new();
    string lastQuery = "";
    bool lastPending;
    int copyRequest;
    Photo? copyingPhoto;
    bool published, showingCopyFeedback;
    string previewDetails = "";
    Photo? previewPhoto;
    BitmapSource? previewVersion;
    readonly Dictionary<ListBoxItem, (Photo photo, IDisposable lease)> thumbnailLeases = new();
    internal ListBox MediaList => list;
    internal TextBox SearchBox => search;
    internal RadioButton PendingFilter => pending;
    public BasketWindow(App app)
    {
        this.app = app; Title = "图片篮子 · 晾图"; Width = 1000; Height = 670; MinWidth = 640; MinHeight = 440;
        Theme.WindowStyle(this);
        var root = new DockPanel { Background = Theme.WindowSurface }; Content = root;
        var top = new DockPanel { Margin = new Thickness(24, 18, 24, 12) };
        auto.IsChecked = app.Settings.AutoHang;
        auto.Click += (_, _) => { app.Settings.AutoHang = auto.IsChecked == true; app.SaveSettings(); };
        DockPanel.SetDock(auto, Dock.Right); top.Children.Add(auto);
        var heading = new StackPanel(); heading.Children.Add(headingTitle); var subtitle=Theme.Text("取下的图片留在这里，随时挂回。", 12, Theme.Muted); heading.Children.Add(subtitle);
        var identity = new StackPanel { Orientation = Orientation.Horizontal };
        var headingArt=new BasketVisual { Width = 44, Height = 53, Margin = new Thickness(0, -3, 13, 0) }; identity.Children.Add(headingArt); identity.Children.Add(heading); top.Children.Add(identity);
        DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);
        var filters = new DockPanel { Margin = new Thickness(24, 0, 24, 14) };
        search.ToolTip = "按文件名搜索"; System.Windows.Automation.AutomationProperties.SetName(search, "搜索篮子文件名");
        var searchField = new StackPanel { Orientation = Orientation.Horizontal };
        var searchLabel = Theme.Text("搜索文件名", 12, Theme.Muted); searchLabel.VerticalAlignment = VerticalAlignment.Center; searchLabel.Margin = new Thickness(0, 0, 8, 0); searchField.Children.Add(searchLabel); searchField.Children.Add(search);
        DockPanel.SetDock(searchField, Dock.Right); filters.Children.Add(searchField);
        var tabs = new StackPanel { Orientation = Orientation.Horizontal }; tabs.Children.Add(all); tabs.Children.Add(pending); filters.Children.Add(tabs);
        DockPanel.SetDock(filters, Dock.Top); root.Children.Add(filters);
        var footer = new DockPanel { Margin = new Thickness(20, 10, 20, 14) };
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        delete = Theme.Button("移到回收站", DeleteSelected); actions.Children.Add(delete);
        takeDown = Theme.Button("取下所选", () => app.Store.TakeDownRange(Selected())); actions.Children.Add(takeDown);
        mount = Theme.Primary("挂上绳子", async () => await app.ReturnToLineRange(Selected())); actions.Children.Add(mount);
        DockPanel.SetDock(actions, Dock.Right); footer.Children.Add(actions); status.VerticalAlignment = VerticalAlignment.Center; footer.Children.Add(status);
        DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        var split = new Grid(); split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        split.RowDefinitions.Add(new RowDefinition { Height=new GridLength(1,GridUnitType.Star) }); split.RowDefinitions.Add(new RowDefinition { Height=GridLength.Auto });
        list.Background = Theme.ControlSurface; list.Foreground = Theme.Ink;
        VirtualizingPanel.SetIsVirtualizing(list, true); VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling); ScrollViewer.SetCanContentScroll(list, true);
        var rowTemplate=ItemTemplate(); var tileTemplate=TileTemplate(); list.ItemTemplate = rowTemplate; list.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);
        var rowStyle = new Style(typeof(ListBoxItem)); rowStyle.Setters.Add(new Setter(HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch)); rowStyle.Setters.Add(new Setter(PaddingProperty, new Thickness(12, 8, 12, 8))); rowStyle.Setters.Add(new Setter(MarginProperty, new Thickness(4, 2, 4, 2))); list.ItemContainerStyle = rowStyle;
        rowStyle.Setters.Add(new Setter(Control.TemplateProperty, (ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
            <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ListBoxItem">
              <Border x:Name="row" Padding="{TemplateBinding Padding}" Background="Transparent" BorderBrush="Transparent" BorderThickness="1" CornerRadius="{DynamicResource ControlRadius}">
                <ContentPresenter/>
              </Border>
              <ControlTemplate.Triggers>
                <Trigger Property="IsMouseOver" Value="True">
                  <Setter TargetName="row" Property="Background" Value="{DynamicResource Hover}"/>
                  <Setter Property="Foreground" Value="{DynamicResource SelectionInk}"/>
                </Trigger>
                <Trigger Property="IsSelected" Value="True">
                  <Setter TargetName="row" Property="Background" Value="{DynamicResource Selection}"/>
                  <Setter TargetName="row" Property="BorderBrush" Value="{DynamicResource Accent}"/>
                  <Setter Property="Foreground" Value="{DynamicResource SelectionInk}"/>
                </Trigger>
                <Trigger Property="IsKeyboardFocused" Value="True">
                  <Setter TargetName="row" Property="BorderBrush" Value="{DynamicResource Accent}"/>
                </Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>
            """)));
        rowStyle.Setters.Add(new EventSetter(LoadedEvent, new RoutedEventHandler(ThumbnailRowLoaded)));
        rowStyle.Setters.Add(new EventSetter(UnloadedEvent, new RoutedEventHandler(ThumbnailRowUnloaded)));
        var tileStyle=new Style(typeof(ListBoxItem),rowStyle); tileStyle.Setters.Add(new Setter(PaddingProperty,new Thickness(5))); tileStyle.Setters.Add(new Setter(MarginProperty,new Thickness(5)));
        var left = new Grid(); left.Children.Add(list); empty.HorizontalAlignment = HorizontalAlignment.Center; empty.VerticalAlignment = VerticalAlignment.Center; empty.TextAlignment = TextAlignment.Center; empty.IsHitTestVisible = false; left.Children.Add(empty);
        var leftPanel = Theme.Panel(left); leftPanel.Margin = new Thickness(16, 0, 8, 0); leftPanel.SetResourceReference(Border.PaddingProperty, "PanelInset"); split.Children.Add(leftPanel);
        var right = new DockPanel(); var rightPanel = Theme.Panel(right); rightPanel.Margin = new Thickness(8, 0, 20, 0);
        details.Margin = new Thickness(18, 12, 18, 12); details.TextWrapping=TextWrapping.Wrap;
        details.SetBinding(ToolTipProperty, new Binding(nameof(TextBlock.Text)) { Source = details });
        var previewActions = new WrapPanel { Margin = new Thickness(12, 8, 12, 8), HorizontalAlignment = HorizontalAlignment.Center };
        copy = Theme.Button("复制", async () => await CopyCurrent());
        pin = Theme.Button("钉在桌面", () => { if (Current is Photo p) app.Pin(p); });
        save = Theme.Button("保存副本…", () => { if (Current is Photo p) app.SaveCopy(p, this); });
        open = Theme.Button("查看 / 编辑", () => { if (Current is Photo p) app.Edit(p); });
        foreach (var button in new[] { copy, pin, open, save }) previewActions.Children.Add(button);
        DockPanel.SetDock(previewActions, Dock.Bottom); right.Children.Add(previewActions);
        var previewContent=new Grid(); previewContent.ColumnDefinitions.Add(new ColumnDefinition()); previewContent.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(0) });
        previewContent.RowDefinitions.Add(new RowDefinition()); previewContent.RowDefinitions.Add(new RowDefinition { Height=GridLength.Auto });
        previewContent.Children.Add(preview); previewContent.Children.Add(details); Grid.SetRow(details,1); right.Children.Add(previewContent);
        Grid.SetColumn(rightPanel, 1); split.Children.Add(rightPanel); root.Children.Add(split);
        search.TextChanged += (_, _) => Refresh(); all.Checked += (_, _) => Refresh(); pending.Checked += (_, _) => Refresh();
        list.SelectionChanged += (_, _) => { if (!refreshing) SelectionChanged(); };
        list.MouseDoubleClick += (_, e) => {
            if (e.ChangedButton == MouseButton.Left && ItemAt(e)?.Content is Row row)
                app.Preview(row.Photo, CurrentRowPhotos());
        };
        list.PreviewMouseRightButtonDown += (_, e) => {
            if (ItemAt(e) is not ListBoxItem item) return;
            if (!item.IsSelected) list.SelectedItem = item.Content;
            item.Focus();
            e.Handled = true;
        };
        list.PreviewMouseRightButtonUp += (_, e) => {
            if (ItemAt(e)?.Content is not Row row) return;
            e.Handled = true;
            ShowPhotoMenu(row.Photo);
        };
        list.PreviewKeyDown += ListKeyDown;
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        bool? galleryMode=null;
        void ApplyThemeLayout()
        {
            var linen=Theme.Current.Id=="linen"; var colorPlay=Theme.Current.Id=="color-play"; var gallery=linen||colorPlay;
            if(galleryMode!=gallery) {
                var selection=Selected();
                list.ItemsPanel=new ItemsPanelTemplate(new FrameworkElementFactory(gallery?typeof(VirtualizingTilePanel):typeof(VirtualizingStackPanel)));
                list.ItemTemplate=gallery?tileTemplate:rowTemplate; list.ItemContainerStyle=gallery?tileStyle:rowStyle;
                foreach(var photo in selection) if(list.Items.Cast<Row>().FirstOrDefault(r=>r.Photo==photo) is Row row && !list.SelectedItems.Contains(row)) list.SelectedItems.Add(row);
                galleryMode=gallery;
            }
            list.Background=gallery?Brushes.Transparent:Theme.ControlSurface;
            subtitle.Visibility=gallery?Visibility.Collapsed:Visibility.Visible;
            var compact = colorPlay && (root.ActualHeight > 0 ? root.ActualHeight : Height) < 530;
            top.Margin=compact?new Thickness(20,6,20,4):gallery?new Thickness(20,14,20,8):new Thickness(24,18,24,12);
            filters.Margin = new Thickness(24, 0, 24, compact ? 6 : 14);
            footer.Margin = compact ? new Thickness(20, 4, 20, 6) : new Thickness(20, 10, 20, 14);
            headingTitle.FontSize=gallery?22:24;
            headingArt.Width=compact?36:gallery?58:44; headingArt.Height=compact?43:gallery?69:53;
            var layoutWidth=root.ActualWidth>0?root.ActualWidth:Width;
            search.Width=gallery?Math.Max(180,Math.Min(360,layoutWidth*.4)):160;
            search.Height=gallery?36:32; searchLabel.Text=gallery?"搜索图片":"搜索文件名";
            leftPanel.Padding=new Thickness(gallery?7:9);
            leftPanel.Margin=new Thickness(16,0,8,0);
            Grid.SetColumn(leftPanel,0); Grid.SetColumnSpan(leftPanel,1);
            Grid.SetRow(rightPanel,0); Grid.SetColumn(rightPanel,1); Grid.SetColumnSpan(rightPanel,1);
            rightPanel.Height=double.NaN;
            rightPanel.Margin=new Thickness(8,0,20,0);
            split.ColumnDefinitions[0].Width=new GridLength(gallery?1.5:1,GridUnitType.Star);
            split.ColumnDefinitions[1].Width=new GridLength(1,GridUnitType.Star);
            preview.Margin=new Thickness(compact?4:gallery?12:20);
            preview.MinHeight = compact ? 110 : 0;
            details.Margin = compact ? new Thickness(10, 2, 10, 2) : new Thickness(18, 12, 18, 12);
            details.MaxHeight = compact ? 38 : double.PositiveInfinity;
            details.TextWrapping = compact ? TextWrapping.NoWrap : TextWrapping.Wrap;
            details.TextTrimming = compact ? TextTrimming.CharacterEllipsis : TextTrimming.None;
            previewContent.ColumnDefinitions[0].Width=new GridLength(1,GridUnitType.Star);
            previewContent.ColumnDefinitions[1].Width=new GridLength(0);
            previewContent.RowDefinitions[0].Height=new GridLength(1,GridUnitType.Star);
            previewContent.RowDefinitions[1].Height=GridLength.Auto;
            Grid.SetColumn(details,0); Grid.SetRow(details,1); details.VerticalAlignment=VerticalAlignment.Top;
            previewActions.HorizontalAlignment=gallery?HorizontalAlignment.Stretch:HorizontalAlignment.Center;
            var inspectorWidth=Math.Max(140,rightPanel.ActualWidth>0?rightPanel.ActualWidth-28:(layoutWidth-68)/(colorPlay?2.7:2)-28);
            foreach(var button in new[]{copy,pin,save,open}) {
                button.Width=gallery?Math.Max(80,(inspectorWidth-22)/2):double.NaN;
                button.MinHeight=gallery && !compact?35:32;
                button.Padding=compact?new Thickness(5,4,5,4):new Thickness(12,7,12,7);
            }
            save.SetResourceReference(BackgroundProperty,gallery?"Accent":"ControlSurface");
            save.SetResourceReference(ForegroundProperty,gallery?"OnAccent":"Ink");
            save.SetResourceReference(BorderBrushProperty,gallery?"Accent":"Outline");
            if(colorPlay && !compact) open.Width=save.Width=Math.Max(120,inspectorWidth-10);
            previewActions.Margin=new Thickness(12,compact?2:8,12,compact?2:8);
            InvalidateMeasure();
        }
        Theme.Changed+=ApplyThemeLayout; root.SizeChanged+=(_,_)=>ApplyThemeLayout(); rightPanel.SizeChanged+=(_,_)=>ApplyThemeLayout();
        app.Store.Changed += StoreChanged;
        app.Store.Copied += OnCopied;
        app.SettingsChanged += SyncSettings;
        Closed += (_, _) => {
            closed = true; decoder.Cancel(); app.Store.Changed -= StoreChanged; Theme.Changed-=ApplyThemeLayout;
            app.SettingsChanged -= SyncSettings;
            if (previewPhoto != null) previewPhoto.PropertyChanged -= PreviewChanged;
            app.Store.Copied -= OnCopied;
            foreach (var item in thumbnailLeases.Keys.ToArray()) ReleaseThumbnailRow(item);
            preview.Source = null; previewPhoto = null; previewVersion = null;
        };
        ApplyThemeLayout();
        Refresh();
    }
    static FrameworkElementFactory StateLabel(double fontSize, Thickness margin)
    {
        var meta = new FrameworkElementFactory(typeof(TextBlock));
        meta.SetBinding(TextBlock.TextProperty, new Binding("State"));
        meta.SetValue(TextBlock.FontSizeProperty, fontSize);
        meta.SetValue(MarginProperty, margin);
        var style = new Style(typeof(TextBlock));
        style.Setters.Add(new Setter(TextBlock.ForegroundProperty, new DynamicResourceExtension("Muted")));
        foreach (var property in new[] { nameof(ListBoxItem.IsSelected), nameof(ListBoxItem.IsMouseOver) })
        {
            var trigger = new DataTrigger {
                Binding = new Binding(property) { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(ListBoxItem), 1) },
                Value = true
            };
            trigger.Setters.Add(new Setter(TextBlock.ForegroundProperty, new DynamicResourceExtension("SelectionMuted")));
            style.Triggers.Add(trigger);
        }
        meta.SetValue(StyleProperty, style);
        return meta;
    }
    DataTemplate TileTemplate()
    {
        var tile=new FrameworkElementFactory(typeof(StackPanel));
        var frame=new FrameworkElementFactory(typeof(Border)); frame.SetValue(Border.BackgroundProperty,Theme.CanvasSurface); frame.SetValue(Border.BorderBrushProperty,Theme.Outline); frame.SetValue(Border.BorderThicknessProperty,new Thickness(.7)); frame.SetResourceReference(Border.CornerRadiusProperty,"ToolRadius"); frame.SetValue(HeightProperty,96d); frame.SetValue(Border.PaddingProperty,new Thickness(3));
        var image=new FrameworkElementFactory(typeof(Image)); image.SetBinding(Image.SourceProperty,new Binding("Photo.Image")); image.SetValue(Image.StretchProperty,Stretch.Uniform); frame.AppendChild(image); tile.AppendChild(frame);
        var title=new FrameworkElementFactory(typeof(TextBlock)); title.SetBinding(TextBlock.TextProperty,new Binding("Name")); title.SetValue(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis); title.SetValue(TextBlock.FontSizeProperty,11d); title.SetValue(MarginProperty,new Thickness(2,5,2,0)); tile.AppendChild(title);
        tile.AppendChild(StateLabel(10, new Thickness(2, 2, 2, 0)));
        return new DataTemplate { VisualTree=tile };
    }
    DataTemplate ItemTemplate()
    {
        var row = new FrameworkElementFactory(typeof(DockPanel));
        var thumb = new FrameworkElementFactory(typeof(Image)); thumb.SetValue(WidthProperty, 88d); thumb.SetValue(HeightProperty, 62d); thumb.SetValue(MarginProperty, new Thickness(0, 0, 14, 0)); thumb.SetBinding(Image.SourceProperty, new Binding("Photo.Image")); thumb.SetValue(Image.StretchProperty, Stretch.Uniform); row.AppendChild(thumb);
        var labels = new FrameworkElementFactory(typeof(StackPanel)); labels.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        var title = new FrameworkElementFactory(typeof(TextBlock)); title.SetBinding(TextBlock.TextProperty, new Binding("Name")); title.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis); title.SetValue(TextBlock.FontSizeProperty, 13d); labels.AppendChild(title);
        labels.AppendChild(StateLabel(11, new Thickness(0, 5, 0, 0))); row.AppendChild(labels);
        return new DataTemplate { VisualTree = row };
    }
    sealed class Row(Photo photo, bool mounted) : INotifyPropertyChanged
    {
        public Photo Photo { get; } = photo;
        public string Name { get; } = Path.GetFileName(photo.Path);
        public string State => (mounted ? "已挂上" : "待挂") + (Photo.Video ? " · 视频" : " · 图片");
        public event PropertyChangedEventHandler? PropertyChanged;
        public void SetMounted(bool value)
        {
            if (mounted == value) return;
            mounted = value;
            PropertyChanged?.Invoke(this, new(nameof(State)));
        }
    }
    void ThumbnailRowLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not ListBoxItem item || closed) return;
        item.DataContextChanged -= ThumbnailRowChanged; item.DataContextChanged += ThumbnailRowChanged;
        RetainThumbnailRow(item, item.Content as Row);
    }
    void ThumbnailRowChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is ListBoxItem item && item.IsLoaded && !closed) RetainThumbnailRow(item, e.NewValue as Row);
    }
    void ThumbnailRowUnloaded(object sender, RoutedEventArgs e)
    {
        if (sender is ListBoxItem item) ReleaseThumbnailRow(item);
    }
    void RetainThumbnailRow(ListBoxItem item, Row? row)
    {
        if (thumbnailLeases.TryGetValue(item, out var previous)) {
            if (row?.Photo == previous.photo) return;
            thumbnailLeases.Remove(item); previous.lease.Dispose();
        }
        if (row == null) return;
        thumbnailLeases[item] = (row.Photo, app.Store.RetainThumbnail(row.Photo));
        _ = app.Store.EnsureThumbnail(row.Photo, notify: app.Store.Items.Contains(row.Photo));
    }
    void ReleaseThumbnailRow(ListBoxItem item)
    {
        item.DataContextChanged -= ThumbnailRowChanged;
        if (thumbnailLeases.Remove(item, out var entry)) entry.lease.Dispose();
    }
    Photo? Current => (list.SelectedItem as Row)?.Photo;
    internal Photo[] CurrentRowPhotos() => list.Items.Cast<Row>().Select(r => r.Photo).ToArray();
    ListBoxItem? ItemAt(MouseEventArgs e) => e.OriginalSource is DependencyObject source
        ? ItemsControl.ContainerFromElement(list, source) as ListBoxItem : null;
    void ShowPhotoMenu(Photo p) => NativeMenu.Show(app.PhotoMenu(p, PhotoMenuContext.Basket, this), this);
    async void ListKeyDown(object sender, KeyEventArgs e)
    {
        var modifiers = Keyboard.Modifiers;
        if (list.SelectedItems.Count == 0) return;
        if (e.Key == Key.Delete && modifiers == ModifierKeys.None) {
            e.Handled = true;
            if (!e.IsRepeat) DeleteSelected();
            return;
        }
        if (list.SelectedItems.Count != 1 || Current is not Photo p) return;
        if (e.Key == Key.C && modifiers == ModifierKeys.Control) {
            e.Handled = true;
            if (!e.IsRepeat && copy.IsEnabled) await CopyCurrent();
        } else if (e.Key == Key.Enter && modifiers == ModifierKeys.None) {
            e.Handled = true;
            if (!e.IsRepeat) app.Preview(p, CurrentRowPhotos());
        } else if (((e.Key == Key.System ? e.SystemKey : e.Key) == Key.F10 && modifiers == ModifierKeys.Shift) ||
                   (e.Key == Key.Apps && modifiers == ModifierKeys.None)) {
            e.Handled = true;
            if (!e.IsRepeat) ShowPhotoMenu(p);
        }
    }
    void SyncSettings()
    {
        auto.IsChecked = app.Settings.AutoHang;
        pin.IsEnabled = list.SelectedItems.Count == 1 && Current is { Video: false } && !app.Settings.GameDoNotDisturb;
    }
    Photo[] Selected() => list.SelectedItems.Cast<Row>().Select(r => r.Photo).ToArray();
    void OnCopied(Photo p)
    {
        if (closed || copyingPhoto != p || Current != p || Selected().Length != 1) return;
        published = true;
        details.Text = "已复制";
    }
    internal async Task CopyCurrent()
    {
        if (closed || Current is not Photo p || Selected().Length != 1) return;
        var request = ++copyRequest;
        bool IsCurrent() => !closed && request == copyRequest && Current == p && Selected().Length == 1;
        copyingPhoto = p;
        published = false;
        copy.IsEnabled = false;
        showingCopyFeedback = true;
        details.Text = "正在复制…";
        try
        {
            var outcome = await app.Store.Copy(p);
            if (!IsCurrent()) return;
            showingCopyFeedback = outcome != CopyOutcome.Cancelled;
            details.Text = outcome switch {
                CopyOutcome.Published => "已复制",
                CopyOutcome.Superseded => "剪贴板已被其他应用更新，请重试",
                _ => previewDetails
            };
        }
        catch
        {
            if (IsCurrent())
                details.Text = published ? "已复制 · 请保持晾图运行以完成粘贴" : "复制失败，请重试";
        }
        finally
        {
            if (!closed && request == copyRequest)
            {
                copyingPhoto = null;
                copy.IsEnabled = Selected().Length == 1;
            }
        }
    }
    void StoreChanged(Photo? _) => Refresh();
    static ScrollViewer? FindScrollViewer(DependencyObject parent)
    {
        if (parent is ScrollViewer viewer) return viewer;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            if (FindScrollViewer(VisualTreeHelper.GetChild(parent, i)) is { } child) return child;
        return null;
    }
    internal void Refresh()
    {
        if (closed) return;
        var query = search.Text.Trim(); var mounted = app.Store.Items.ToHashSet();
        var pendingOnly = pending.IsChecked == true;
        var filterChanged = lastPending != pendingOnly || !query.Equals(lastQuery, StringComparison.OrdinalIgnoreCase);
        lastQuery = query; lastPending = pendingOnly;
        var photos = app.Store.Collection.AsEnumerable().Reverse().Where(p => (!pendingOnly || !mounted.Contains(p))
            && (query.Length == 0 || Path.GetFileName(p.Path).Contains(query, StringComparison.OrdinalIgnoreCase))).ToArray();
        if (list.ItemsSource is Row[] previous && previous.Select(r => r.Photo).SequenceEqual(photos)) {
            foreach (var row in previous) row.SetMounted(mounted.Contains(row.Photo));
            if (filterChanged) FindScrollViewer(list)?.ScrollToTop();
        } else {
            var viewer = FindScrollViewer(list);
            var offset = filterChanged ? 0 : viewer?.VerticalOffset ?? 0;
            var selected = Selected().Select(p => p.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var rows = photos.Select(p => new Row(p, mounted.Contains(p))).ToArray();
            refreshing = true;
            try {
                list.ItemsSource = rows;
                foreach (var row in rows.Where(r => selected.Contains(r.Photo.Path))) list.SelectedItems.Add(row);
                viewer?.ScrollToVerticalOffset(offset);
            } finally { refreshing = false; }
        }
        empty.Text = app.Store.Collection.Count == 0 ? "篮子还是空的\n截一张图，或开启剪贴板图片接收。" : "这里没有符合条件的图片"; empty.Visibility = photos.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        SelectionChanged();
    }
    void SelectionChanged()
    {
        var selected = Selected(); status.Text = $"{list.Items.Count} 项 · 已选 {selected.Length} 项"; headingTitle.Text=$"图片篮子 ({app.Store.Collection.Count})";
        mount.IsEnabled = selected.Any(p => !app.Store.Items.Contains(p)); takeDown.IsEnabled = selected.Any(app.Store.Items.Contains); delete.IsEnabled = selected.Length > 0;
        save.IsEnabled = open.IsEnabled = selected.Length == 1;
        SyncSettings();
        var photo = selected.Length == 1 ? Current : null;
        if (photo != previewPhoto)
        {
            if (previewPhoto != null) previewPhoto.PropertyChanged -= PreviewChanged;
            if (photo is { Video: true }) photo.PropertyChanged += PreviewChanged;
            ++copyRequest;
            copyingPhoto = null;
            showingCopyFeedback = false;
        }
        copy.IsEnabled = photo != null && copyingPhoto == null;
        if (photo != null && photo == previewPhoto && photo.Image == previewVersion) return;
        previewPhoto = photo; previewVersion = photo?.Image;
        decoder.Cancel();
        preview.Source = previewVersion;
        SetPreviewDetails(photo == null ? "选择一项查看大图；按 Ctrl / Shift 多选。" : Path.GetFileName(photo.Path) + (photo.Video ? "\n视频 · 点击查看 / 编辑可裁剪" : "\n正在载入预览…"));
        if (photo is { Video: true }) _ = app.Store.EnsureThumbnail(photo, notify: app.Store.Items.Contains(photo));
        else if (photo != null) _ = LoadPreview(photo, decoder.Start());
    }
    void PreviewChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!closed && sender == previewPhoto && e.PropertyName == nameof(Photo.Image))
            preview.Source = previewVersion = previewPhoto!.Image;
    }
    void SetPreviewDetails(string text)
    {
        // The preview can finish after copy starts. Keep its latest details for cancellation.
        previewDetails = text;
        if (!showingCopyFeedback) details.Text = text;
    }
    async Task LoadPreview(Photo photo, CancellationToken token)
    {
        try {
            await Task.Delay(80, token);
            var bitmap = await decoder.Load(photo.Path, token);
            if (token.IsCancellationRequested) return;
            preview.Source = bitmap; SetPreviewDetails($"{Path.GetFileName(photo.Path)}\n{bitmap.PixelWidth} × {bitmap.PixelHeight} px");
        } catch (Exception e) { if (!token.IsCancellationRequested) SetPreviewDetails("无法预览：" + e.Message); }
    }
    void DeleteSelected()
    {
        var selected = Selected(); if (selected.Length == 0) return;
        app.DeletePhotos(selected, this);
    }
}
