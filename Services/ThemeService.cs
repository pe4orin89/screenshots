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
    private static readonly string[] Keys =
    {
        "BackgroundBrush", "SurfaceBrush", "ToolSurfaceBrush", "PropertiesSurfaceBrush", "RaisedBrush", "BorderBrush", "TextBrush", "MutedBrush", "AccentBrush", "AccentTextBrush",
        "ToolbarBrush", "WorkspaceBrush", "InputBrush", "HoverBrush", "SelectedBrush", "SelectedBorderBrush", "TabBarBrush", "CardBrush", "CardAltBrush", "InfoBrush", "ThumbBrush", "WarningBrush",
        "CaptureButtonBrush", "CaptureButtonTextBrush", "OpenButtonBrush", "OpenButtonTextBrush", "PasteButtonBrush", "PasteButtonTextBrush", "StitchButtonBrush", "StitchButtonTextBrush", "CopyButtonBrush", "CopyButtonTextBrush", "SaveButtonBrush", "SaveButtonTextBrush", "DangerBrush"
    };
    private static readonly string[] Blue =
    {
        "#1A2333", "#202B40", "#202B40", "#243149", "#192438", "#384960", "#EFF4FB", "#A7B7CC", "#A9C8FA", "#15253F",
        "#202B40", "#162031", "#192438", "#354F73", "#354F73", "#617FA8", "#202B40", "#243149", "#202B40", "#203D4D", "#526D88", "#FFD289",
        "#354F73", "#A9C8FA", "#192438", "#D7DEEE", "#192438", "#D7DEEE", "#44395E", "#E3D5FA", "#192438", "#F0F3FA", "#A1C3F6", "#15253F", "#F4A5AF"
    };
    private static readonly string[] Graphite =
    {
        "#202125", "#26272C", "#26272C", "#292B30", "#313339", "#3B3E45", "#F0F0F3", "#B5B5BF", "#AAD6C6", "#142923",
        "#26272C", "#1B1C20", "#313339", "#364742", "#364742", "#55756A", "#26272C", "#292B30", "#26272C", "#363E4A", "#6B6B77", "#E8CB96",
        "#364742", "#AAD6C6", "#313339", "#D7DEEE", "#313339", "#D7DEEE", "#443D4B", "#E5D9EF", "#313339", "#F0F3FA", "#9BCEBD", "#142923", "#EDACB5"
    };
    private static readonly string[] Light =
    {
        "#EDEFF2", "#F7F8FA", "#F7F8FA", "#F7F8FA", "#FFFFFF", "#CCD4DD", "#272B31", "#59616B", "#235E72", "#FFFFFF",
        "#F4F6F8", "#E1E5EA", "#FFFFFF", "#DAEAF0", "#DAEAF0", "#85AEBB", "#F7F8FA", "#F7F8FA", "#F7F8FA", "#E1EDF1", "#858F9A", "#805200",
        "#DAEAF0", "#235E72", "#FFFFFF", "#424D5C", "#FFFFFF", "#424D5C", "#ECE2EF", "#624A6C", "#FFFFFF", "#303F52", "#2B697D", "#FFFFFF", "#A92D42"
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
