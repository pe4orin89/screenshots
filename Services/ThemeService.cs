using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Screenshots.Services;

public sealed record ThemeChoice(string Id, string SourceName)
{
    public string Name => L.T(SourceName);
    public override string ToString() => Name;
}

public static class ThemeService
{
    public static readonly ThemeChoice[] Choices = { new("blue", "Синяя"), new("graphite", "Графитовая"), new("light", "Светло-серая") };
    // Match the three Preview 9 palettes. A row defines the same role across all themes.
    private static readonly Dictionary<string, (string Blue, string Graphite, string Light)> Colours = new()
    {
        ["WorkspaceBrush"]             = ("#0D1625", "#18191B", "#E4E9EF"),
        ["BackgroundBrush"]            = ("#111D2F", "#202124", "#EDF1F5"),
        ["SurfaceBrush"]               = ("#18263C", "#26272B", "#F8FAFC"),
        ["ToolbarBrush"]               = ("#18263C", "#26272B", "#F8FAFC"),
        ["PropertiesSurfaceBrush"]     = ("#18263B", "#25262A", "#F4F6F9"),
        ["CardBrush"]                  = ("#202F47", "#303135", "#FFFFFF"),
        ["RaisedBrush"]                = ("#273952", "#393B40", "#FFFFFF"),
        ["InputBrush"]                 = ("#101E32", "#1C1D21", "#FFFFFF"),
        ["DividerBrush"]               = ("#2A3A52", "#3B3C41", "#DCE2EA"),
        ["BorderBrush"]                = ("#354966", "#484A50", "#CCD5E0"),
        ["IslandBrush"]                = ("#F2283952", "#F237383D", "#F7FFFFFF"),
        ["IslandBorderBrush"]          = ("#405F85B3", "#33D4D6DF", "#26324966"),
        ["TextBrush"]                  = ("#F0F5FF", "#F4F5F7", "#192635"),
        ["MutedBrush"]                 = ("#ABBED7", "#BDBFC7", "#566475"),
        ["IconBrush"]                  = ("#CFDDF1", "#DBDDE3", "#405063"),
        ["AccentBrush"]                = ("#94C6FF", "#8FE2C4", "#006B70"),
        ["SaveButtonBrush"]            = ("#89BDFF", "#8DE0C1", "#006A70"),
        ["ActionHoverBrush"]           = ("#A4CEFF", "#A4EACE", "#005C61"),
        ["SaveButtonTextBrush"]        = ("#082448", "#0C3026", "#FFFFFF"),
        ["CaptureButtonBrush"]         = ("#273F60", "#2D4841", "#D9EFEE"),
        ["TabSelectedBrush"]           = ("#304767", "#3D4045", "#E0E9EF"),
        ["HoverBrush"]                 = ("#354C6B", "#484A51", "#DFE7EE"),
        ["SelectedBrush"]              = ("#284F7E", "#2D5549", "#CFEBEA"),
        ["SelectedBorderBrush"]        = ("#679CDA", "#69B399", "#34878A"),
        ["ThumbBrush"]                 = ("#587291", "#777982", "#8493A5"),
        ["TrackBrush"]                 = ("#415575", "#55575F", "#CAD4DF"),
        ["DangerBrush"]                = ("#FFA4AD", "#FFA4AD", "#AD2D42"),
        ["WarningBrush"]               = ("#FFD289", "#E8CB96", "#805200"),
    };

    private static readonly Dictionary<string, string> Roles = new()
    {
        ["ToolSurfaceBrush"] = "SurfaceBrush",
        ["TabBarBrush"] = "SurfaceBrush",
        ["CardAltBrush"] = "SurfaceBrush",
        ["AccentTextBrush"] = "SaveButtonTextBrush",
        ["InfoBrush"] = "SelectedBrush",
        ["CaptureButtonTextBrush"] = "AccentBrush",
        ["OpenButtonBrush"] = "SurfaceBrush",
        ["OpenButtonTextBrush"] = "IconBrush",
        ["PasteButtonBrush"] = "SurfaceBrush",
        ["PasteButtonTextBrush"] = "IconBrush",
        ["StitchButtonBrush"] = "RaisedBrush",
        ["StitchButtonTextBrush"] = "TextBrush",
        ["CopyButtonBrush"] = "SurfaceBrush",
        ["CopyButtonTextBrush"] = "TextBrush",
    };

    public static string CurrentId { get; private set; } = "blue";
    public static string NormalizeId(string? id) => Array.Exists(Choices, theme => theme.Id == id) ? id! : "blue";
    public static string CurrentName => Array.Find(Choices, theme => theme.Id == CurrentId)!.Name;
    public static string NextId => Choices[(Array.FindIndex(Choices, theme => theme.Id == CurrentId) + 1) % Choices.Length].Id;
    public static bool IsLight => CurrentId == "light";
    public static event Action? Changed;
    public static Color Color(string key) => PaletteColor(CurrentId, key);
    public static Color PaletteColor(string theme, string key)
    {
        if (!Colours.TryGetValue(Roles.GetValueOrDefault(key, key), out var colours))
            throw new ArgumentException("Unknown theme colour: " + key);
        var hex = theme switch { "graphite" => colours.Graphite, "light" => colours.Light, _ => colours.Blue };
        return (Color)ColorConverter.ConvertFromString(hex);
    }
    public static System.Drawing.Color DrawingColor(string key)
    {
        Color color = Color(key); return System.Drawing.Color.FromArgb(color.A, color.R, color.G, color.B);
    }
    public static void Apply(string? id)
    {
        CurrentId = NormalizeId(id);
        var resources = Application.Current.Resources;
        foreach (string key in Colours.Keys)
        {
            var colour = Color(key);
            if (key == "IslandBrush" && SystemParameters.HighContrast) colour.A = 255;
            var brush = new SolidColorBrush(colour);
            brush.Freeze();
            resources[key] = brush;
        }
        foreach (var role in Roles) resources[role.Key] = resources[role.Value];
        var checker = new DrawingGroup();
        var light = new SolidColorBrush((Color)ColorConverter.ConvertFromString(IsLight ? "#FFF3F4F6" : "#FF46505E"));
        var dark = new SolidColorBrush((Color)ColorConverter.ConvertFromString(IsLight ? "#FFD5D9DF" : "#FF343D49"));
        using (var dc = checker.Open()) { dc.DrawRectangle(light, null, new Rect(0, 0, 24, 24)); dc.DrawRectangle(dark, null, new Rect(0, 0, 12, 12)); dc.DrawRectangle(dark, null, new Rect(12, 12, 12, 12)); }
        var transparency = new DrawingBrush(checker) { TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, 24, 24), Stretch = Stretch.None };
        transparency.Freeze(); Application.Current.Resources["TransparencyGridBrush"] = transparency;
        foreach (Window window in Application.Current.Windows)
        {
            IntPtr handle = new WindowInteropHelper(window).Handle;
            if (handle != IntPtr.Zero) Native.StyleTitleBar(handle);
        }
        Changed?.Invoke();
    }
}
