using Avalonia.Controls;
using Screenshots.Mac.Core;

namespace Screenshots.Mac;

public sealed partial class MainWindow
{
    private Task<string?> Colour(Window owner, string initial, Action<string>? previewChanged = null) =>
        Dialogs.Colour(owner, initial, previewChanged, preferences);
}

internal static class SavedPalette
{
    internal static readonly string[] Colours =
    [
        "#FFFFFFFF", "#FFE5E7EB", "#FFD1D5DB", "#FF6B7280", "#FF252528", "#FF000000",
        "#FFEA6474", "#FFFFD166", "#FFFFEDC2", "#FFDDEFE5", "#FF4DBF8D", "#FF53D8CB",
        "#FFD9E9F5", "#FF5AA5FF", "#FFA88CFF", "#FFF0DDF1"
    ];

    internal static string At(Preferences? settings, int index)
    {
        if (settings == null || index >= settings.PaletteColors.Count) return Colours[index];
        string? colour = settings.PaletteColors[index];
        return Dialogs.ValidColour(colour) ? Dialogs.Normalize(colour!) : Colours[index];
    }

    internal static void Replace(Preferences settings, int index, string? value)
    {
        var updated = settings.PaletteColors.ToList();
        while (updated.Count <= index) updated.Add(null);
        updated[index] = value;
        var previous = settings.PaletteColors;
        settings.PaletteColors = updated;
        try { settings.Save(PlatformServices.SettingsPath); }
        catch { settings.PaletteColors = previous; throw; }
    }
}
