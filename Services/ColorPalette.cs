using System;
using System.Linq;
using System.Windows.Media;
using Screenshots.Views;

namespace Screenshots.Services;

internal static class ColorPalette
{
    internal static event Action? Changed;
    internal static string[] Colors => ColorPickerDialog.Presets.Select((fallback, index) => App.Settings.PaletteColors is { } colors && index < colors.Count && ColorPickerDialog.TryParseHex(colors[index] ?? "", out var value) ? value.ToString() : fallback).ToArray();
    internal static void Replace(int index, Color color)
    {
        if (index < 0 || index >= ColorPickerDialog.Presets.Length) throw new ArgumentOutOfRangeException(nameof(index));
        var previous = App.Settings.PaletteColors; var colors = Colors; colors[index] = color.ToString(); App.Settings.PaletteColors = colors.ToList();
        try { App.Store.SaveSettings(App.Settings); }
        catch { App.Settings.PaletteColors = previous; throw; }
        Changed?.Invoke();
    }
    internal static void Reset(int index) => Replace(index, (Color)ColorConverter.ConvertFromString(ColorPickerDialog.Presets[index]));
}
