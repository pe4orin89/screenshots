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
    public static readonly ThemeChoice[] Choices = { new("blue", L.T("Синяя")), new("graphite", L.T("Графитовая")), new("light", L.T("Светло-серая")) };
    private static readonly string[] Keys =
    {
        "BackgroundBrush", "SurfaceBrush", "ToolSurfaceBrush", "PropertiesSurfaceBrush", "RaisedBrush", "BorderBrush", "TextBrush", "MutedBrush", "AccentBrush", "AccentTextBrush",
        "ToolbarBrush", "WorkspaceBrush", "InputBrush", "HoverBrush", "SelectedBrush", "SelectedBorderBrush", "TabBarBrush", "CardBrush", "CardAltBrush", "InfoBrush", "ThumbBrush", "WarningBrush",
        "CaptureButtonBrush", "CaptureButtonTextBrush", "OpenButtonBrush", "OpenButtonTextBrush", "PasteButtonBrush", "PasteButtonTextBrush", "StitchButtonBrush", "StitchButtonTextBrush", "CopyButtonBrush", "CopyButtonTextBrush", "SaveButtonBrush", "SaveButtonTextBrush", "DangerBrush"
    };
    private static readonly string[] Blue =
    {
        "#0C1420", "#172437", "#132033", "#1B2534", "#243449", "#35475F", "#EFF4FB", "#A7B7CC", "#53D8CB", "#072D2C",
        "#121F30", "#0A101A", "#111D2C", "#2C425B", "#254B54", "#539B9D", "#101C2B", "#223147", "#1C2D42", "#203D4D", "#526D88", "#FFD289",
        "#69DDD0", "#082D2A", "#243D60", "#C5DDFF", "#304366", "#CADBFF", "#44395E", "#E3D5FA", "#25494B", "#C3F0E5", "#344D73", "#E0ECFF", "#F4A5AF"
    };
    private static readonly string[] Graphite =
    {
        "#1B1B1E", "#252528", "#222225", "#29292D", "#35353B", "#494950", "#F0F0F3", "#B5B5BF", "#BED3F1", "#1F2C3E",
        "#232327", "#151518", "#202024", "#41414A", "#394451", "#71859E", "#1E1E22", "#313137", "#2B2B31", "#363E4A", "#6B6B77", "#E8CB96",
        "#C1D5EC", "#1D2C3C", "#333D4D", "#D5E3F8", "#3A3C48", "#E0E2F0", "#443D4B", "#E5D9EF", "#35433F", "#D5E9DD", "#3C4659", "#E1E9F9", "#EDACB5"
    };
    private static readonly string[] Light =
    {
        "#ECEDEF", "#F5F5F6", "#E5E7E9", "#F0F1F3", "#E4E7EB", "#BBC1C8", "#272B31", "#59616B", "#24686C", "#FFFFFF",
        "#EEEEF0", "#CACDD1", "#FFFFFF", "#D5DCE2", "#D2E4E5", "#4D8085", "#E1E4E8", "#FAFAFB", "#EAEDF0", "#E1EDF1", "#858F9A", "#805200",
        "#D3E9E5", "#174D46", "#DDE6EF", "#2C475F", "#E1E3EF", "#414366", "#ECE2EF", "#624A6C", "#DAE8E0", "#26513C", "#D6E2F2", "#24486A", "#A92D42"
    };
    public static string CurrentId { get; private set; } = "blue";
    public static string NormalizeId(string? id) => Array.Exists(Choices, theme => theme.Id == id) ? id! : "blue";
    public static string CurrentName => Array.Find(Choices, theme => theme.Id == CurrentId)!.Name;
    public static string NextId => Choices[(Array.FindIndex(Choices, theme => theme.Id == CurrentId) + 1) % Choices.Length].Id;
    public static bool IsLight => CurrentId == "light";
    public static event Action? Changed;
    public static Color Color(string key)
    {
        int index = Array.IndexOf(Keys, key);
        if (index < 0) throw new ArgumentException("Unknown theme colour: " + key);
        var palette = CurrentId switch { "graphite" => Graphite, "light" => Light, _ => Blue };
        return (Color)ColorConverter.ConvertFromString(palette[index]);
    }
    public static System.Drawing.Color DrawingColor(string key)
    {
        Color color = Color(key); return System.Drawing.Color.FromArgb(color.A, color.R, color.G, color.B);
    }
    public static void Apply(string? id)
    {
        CurrentId = NormalizeId(id);
        for (int index = 0; index < Keys.Length; index++)
        {
            var brush = new SolidColorBrush(Color(Keys[index])); brush.Freeze(); Application.Current.Resources[Keys[index]] = brush;
        }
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
