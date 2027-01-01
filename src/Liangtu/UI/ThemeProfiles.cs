namespace Liangtu;

public sealed record ThemeProfile(string Id, string Name, string Description, bool Dark, string Material, double FrameRadius, double ShadowOpacity, IReadOnlyDictionary<string, string> Colors)
{
    public Color Color(string name) => (Color)ColorConverter.ConvertFromString(Colors[name]);
    public double ControlRadius => Id switch {
        "porcelain" or "walnut-study" or "retro-post" => 5,
        "linen" or "celadon-tea" => 5.5, "color-play" => 6, _ => 4
    };
    public double ToolRadius => Id switch { "porcelain" => 4, "darkroom" => 0, "linen" => 7, "color-play" => 9,
        "walnut-study" or "retro-post" => 4, "celadon-tea" => 5, "cyanotype" => 2, _ => Material == "woven" ? 3 : 5 };
    public Thickness PhotoMat => Id switch { "porcelain" => new(6, 6, 6, 12), "darkroom" => new(10, 7, 10, 15), "linen" => new(7, 7, 7, 21), "color-play" => new(8, 8, 12, 14),
        "walnut-study" => new(8,8,8,14), "celadon-tea" => new(7,7,7,16), "cyanotype" => new(9,9,9,17), "retro-post" => new(10,10,10,18), _ => new(4) };
    public double BasketArtWidth => Id is "linen" or "color-play" or "walnut-study" or "celadon-tea" or "cyanotype" or "retro-post" ? 104 : 72;
    public double BasketArtHeight => BasketArtWidth == 104 ? 123.5 : 86;
    public double BasketButtonWidth => BasketArtWidth + 8;
    public double PhotoImageRadius => Id=="color-play" ? 4 : Math.Max(0,FrameRadius-4);
    public bool OriginalArtwork => Id is "porcelain" or "darkroom" or "linen" or "color-play" or "walnut-study" or "celadon-tea" or "cyanotype" or "retro-post";
}

public static class ThemeProfiles
{
    public static readonly ThemeProfile Sky = new("sky", "晴空", "冷白帆布 · 珊瑚夹子 · 清透蓝灰", false, "canvas", 13, .12, Palette(
        "#F3F3F3", "#FFFFFF", "#1A1A1A", "#5C5C5C", "#0067C0", "#DFDFDF", "#E5F1FB", "#EBEBEB",
        "#004E8C", "#3B5B78", "#C42B1C",
        "#6A8295", "#F28D70", "#C3654C", "#E27858", "#FFE2C9", "#EAF3F7", "#779AAC", "#B8D2E1", "#435F72", "#93ADBE", "#CADCE7", "#FFFFFF", "#EAF7FBFE", "#9CB6C8", "#F7FAFC"));
    public static readonly ThemeProfile Paper = new("paper", "纸与木", "暖纸肌理 · 橡木夹子 · 编织收纳", false, "woven", 7, .09, Palette(
        "#F3EEE5", "#FFFCF6", "#42392F", "#746858", "#996342", "#DCD1BF", "#EADAC5", "#E5DDCF",
        "#704126", "#665441", "#A33225",
        "#A18C70", "#D9AA70", "#946A3E", "#BD8B53", "#F1D7B4", "#E9DBC2", "#9B8365", "#B99870", "#6F5841", "#B89B78", "#CCB593", "#FAF0DB", "#FFFFFAF1", "#C6B49A", "#FFF9EE"));
    public static readonly ThemeProfile Night = new("night", "夜航", "石墨金属 · 冷青细节 · 安静工作台", true, "metal", 9, .2, Palette(
        "#202020", "#2B2B2B", "#F5F5F5", "#B5B5B5", "#60CDFF", "#3A3A3A", "#263D4E", "#191919",
        "#C7ECFF", "#B3D0E2", "#FF99A4",
        "#879BAA", "#ABBCC8", "#46596B", "#758C9F", "#E8F2F8", "#26394A", "#6C8598", "#547286", "#101E2B", "#91A9B9", "#425C70", "#92AABD", "#FF273A4B", "#6E8DA4", "#273A4B"));
    public static readonly ThemeProfile Porcelain = new("porcelain", "白瓷工作室", "白釉收纳 · 银夹 · 精细描边", false, "porcelain", 6, .08, Palette(
        "#EEF3F7", "#FFFFFF", "#243747", "#526679", "#2C6586", "#C5D5DF", "#DCEBF3", "#E4EDF2",
        "#23516F", "#485F72", "#AC342C",
        "#A0B4C4", "#F3F7FA", "#6F879C", "#ADBECD", "#FFFFFF", "#EDF4F8", "#7894AA", "#BACFDD", "#71899A", "#91A7B9", "#C6D8E3", "#FFFFFF", "#FFFAFCFE", "#A6BDCD", "#FFFFFF"));
    public static readonly ThemeProfile Darkroom = new("darkroom", "暗房实验室", "冲孔钢篮 · 金属夹 · 底片相框", true, "perforated", 1, .13, Palette(
        "#151618", "#202124", "#F0EEE9", "#B6B4AD", "#F3A453", "#4D4D50", "#473522", "#101113",
        "#FFBB77", "#CDC3B6", "#FF998F",
        "#73777D", "#9DA2A9", "#35383E", "#555B65", "#E3E6EB", "#393C42", "#767C85", "#5A6069", "#17191D", "#B3BAC4", "#606670", "#A4ABB4", "#FF1D1F22", "#64666B", "#2B2C30"));
    public static readonly ThemeProfile Linen = new("linen", "棉麻画室", "藤编篮 · 木夹 · 棉纸留白", false, "wicker", 2, .09, Palette(
        "#F3EADF", "#FFF9F0", "#493A2D", "#76624F", "#AF573F", "#DDCCB9", "#F0DCCC", "#EDE3D6",
        "#843D29", "#69523E", "#A33225",
        "#B4936B", "#D7A368", "#876039", "#AA7747", "#F3D7B0", "#C59864", "#795332", "#BC8B53", "#62472F", "#815438", "#976D43", "#E6C391", "#FFFFFAEE", "#C5B292", "#FFF8EC"));
    public static readonly ThemeProfile ColorPlay = new("color-play", "柔彩积木", "软胶桶 · 圆头夹 · 叠色相框", false, "silicone", 12, .07, Palette(
        "#F1F3F6", "#FFFFFF", "#293F42", "#566E70", "#397565", "#D8DFE4", "#E0EFE8", "#F7F8FA",
        "#285E50", "#456363", "#AC342C",
        "#B3B7A5", "#A6CABB", "#648878", "#7FA391", "#E1F2E9", "#9BB8A0", "#5C7F68", "#C4DAC4", "#5E7C64", "#EEDBA4", "#8AA98F", "#E7F2DF", "#FFFFFFFF", "#BCD0CF", "#FFFFFF"));
    public static readonly ThemeProfile WalnutStudy = new("walnut-study", "胡桃书房", "深胡桃木 · 鞍皮挂篮 · 黄铜暖光", true, "walnut", 5, .22, Palette(
        "#1B1612", "#26201B", "#F2EAE0", "#BDAF9E", "#D99B52", "#4A3D32", "#3D2E20", "#14100D",
        "#F7D9A8", "#D9C3A8", "#FF9C8F",
        "#A7835D", "#BC874B", "#67452D", "#855530", "#FFE1AA", "#92542E", "#563425", "#C69755", "#301D13", "#AD7540", "#704833", "#D9AD78", "#FF2B221B", "#8C6B43", "#2E2620"));
    public static readonly ThemeProfile CeladonTea = new("celadon-tea", "青瓷茶室", "龙泉青釉 · 竹编提手 · 宣纸微澜", false, "celadon", 8, .08, Palette(
        "#EDF3EE", "#FAFDFA", "#22352C", "#4E6659", "#336E5A", "#C3D5C9", "#D6E7DC", "#E3ECE5",
        "#1F4F3E", "#3A5A4C", "#B0332C",
        "#998768", "#AED0BA", "#57806A", "#78A78C", "#F4FFF5", "#B5D5C6", "#64957D", "#E3F4E9", "#365F52", "#B99759", "#91B6A4", "#FFFFFF", "#FFFAFDF9", "#9AB6A6", "#F6FBF7"));
    public static readonly ThemeProfile Cyanotype = new("cyanotype", "蓝晒工坊", "普鲁士蓝 · 丹宁挂袋 · 图纸白边", true, "cyanotype", 2, .18, Palette(
        "#0F1D2E", "#182A40", "#EBF3FA", "#9EB8CF", "#7CC4FA", "#35506E", "#233F5E", "#0A1421",
        "#D6ECFF", "#B4CEE6", "#FF9E96",
        "#859CB4", "#DBECFC", "#53789B", "#779ABC", "#FFFFFF", "#315D8B", "#729ABA", "#A2C1DF", "#10233A", "#DAEFFF", "#527FA8", "#ACD9FF", "#FF14263B", "#7DA6CB", "#1D334D"));
    public static readonly ThemeProfile RetroPost = new("retro-post", "复古邮局", "牛皮邮袋 · 朱漆木夹 · 邮票明信片", false, "postal", 4, .10, Palette(
        "#F5EEE2", "#FFFBF3", "#3D2B22", "#6E584B", "#B83E2F", "#DACBB6", "#EEDAC8", "#ECE3D4",
        "#8A2B1F", "#5E4539", "#A82D22",
        "#997455", "#CB4B35", "#873729", "#A33626", "#FFD7BB", "#C39358", "#905C37", "#9C422E", "#583A2B", "#BC583D", "#AC7E4B", "#F1D4AB", "#FFFFFCF5", "#C6B196", "#FFF9EE"));
    public static IReadOnlyList<ThemeProfile> All { get; } = new[] {
        Porcelain, Darkroom, Linen, ColorPlay, WalnutStudy, CeladonTea, Cyanotype, RetroPost, Sky, Paper, Night
    };
    public static ThemeProfile Resolve(string? id, bool systemDark) => All.FirstOrDefault(p => p.Id == id) ?? (systemDark ? Night : Sky);
    public static bool Valid(string? id) => id == "system" || All.Any(p => p.Id == id);
    static string OnAccent(string accent, string window)
    {
        static double Linear(byte channel) {
            var v = channel / 255d;
            return v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4);
        }
        static double Luminance(string hex) {
            var c = (Color)ColorConverter.ConvertFromString(hex);
            return .2126 * Linear(c.R) + .7152 * Linear(c.G) + .0722 * Linear(c.B);
        }
        var light = Luminance(accent) + .05;
        if (1.05 / light >= 4.5) return "#FFFFFF";
        return light / (Luminance(window) + .05) >= 4.5 ? window : "#000000";
    }
    static string HoverColor(string control, string selection)
    {
        var a = (Color)ColorConverter.ConvertFromString(control);
        var b = (Color)ColorConverter.ConvertFromString(selection);
        static int Mix(byte x, byte y) => (55 * x + 45 * y + 50) / 100;
        return $"#{Mix(a.R,b.R):X2}{Mix(a.G,b.G):X2}{Mix(a.B,b.B):X2}";
    }
    static IReadOnlyDictionary<string, string> Palette(string window, string control, string ink, string muted, string accent, string outline, string selection, string canvas,
        string selectionInk, string selectionMuted, string dangerInk,
        string rope, string pegFace, string pegEdge, string pegBack, string pegHighlight, string basketFill, string basketEdge, string basketTrim, string basketInside, string strap, string weave, string basketHighlight, string frameFill, string frameEdge, string actionFill)
        => new Dictionary<string, string> {
            ["WindowSurface"]=window,["ControlSurface"]=control,["Ink"]=ink,["Muted"]=muted,["Accent"]=accent,["Outline"]=outline,["Selection"]=selection,["Hover"]=HoverColor(control, selection),["CanvasSurface"]=canvas,
            ["Rope"]=rope,["PegFace"]=pegFace,["PegEdge"]=pegEdge,["PegBack"]=pegBack,["PegSide"]=pegEdge,["PegHighlight"]=pegHighlight,
            ["BasketFill"]=basketFill,["BasketEdge"]=basketEdge,["BasketTrim"]=basketTrim,["BasketInside"]=basketInside,["BasketStrap"]=strap,["BasketWeave"]=weave,["BasketHighlight"]=basketHighlight,
            ["FrameFill"]=frameFill,["FrameEdge"]=frameEdge,["ActionFill"]=actionFill,["ActionInk"]=ink,["Surface"]=control,
            ["SelectionInk"]=selectionInk,["SelectionMuted"]=selectionMuted,["DangerInk"]=dangerInk,
            ["OnAccent"]=OnAccent(accent, window)
        };
}
