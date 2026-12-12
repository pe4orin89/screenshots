using System.Text.Json;

namespace Screenshots.Mac.Core;

public sealed record ScreenRegion(int X, int Y, int Width, int Height);

public sealed class Preferences
{
    public string? InterfaceLanguage { get; set; }
    public string Theme { get; set; } = "Blue";
    public string OcrLanguage { get; set; } = "eng+rus";
    public string ExportFormat { get; set; } = "PNG";
    public int JpegQuality { get; set; } = 92;
    public List<string?> PaletteColors { get; set; } = new();
    public static readonly string[] OcrCodes = ["eng", "rus", "spa", "fra", "deu"];

    public static string NormalizeOcrLanguages(string? languages)
    {
        var codes = (languages ?? "").Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var selected = OcrCodes.Where(code => codes.Contains(code, StringComparer.OrdinalIgnoreCase)).ToArray();
        return selected.Length == 0 ? "eng+rus" : string.Join('+', selected);
    }
    public string[]? CaptureHotkeys { get; set; }
    public ScreenRegion? LastRegion { get; set; }
    public bool KeepHistory { get; set; } = true;
    public int HistoryLimit { get; set; } = 100;
    public bool AlwaysOnTop { get; set; }
    public Dictionary<Tool, Mark> Tools { get; set; } = new();
    public List<DrawingStyle> Styles { get; set; } = new();
    public Guid? SelectedStyleId { get; set; }

    public Mark For(Tool tool)
    {
        if (!Tools.TryGetValue(tool, out var value))
        {
            value = new Mark { Tool = tool, Thickness = tool == Tool.Arrow ? 6 : 2 };
            if (tool == Tool.Step) { value.StepColorsSeparated = true; value.Color = "#FFFFFFFF"; value.Fill = "#FFEA6474"; }
            if (tool == Tool.ProcessBlock) { value.Fill = "#FFF0EDFF"; value.Color = "#FF7450BF"; value.ConnectorColor = "#FF7450BF"; value.FontSize = 22; }
            Tools[tool] = value;
        }
        var copy = value.Clone(); copy.Id = Guid.NewGuid(); copy.Tool = tool;
        ResetGeometry(copy);
        return copy;
    }

    public void SetDefault(Mark mark, bool useArrowBend = false)
    {
        var style = mark.Clone();
        ResetGeometry(style);
        if (style.Tool == Tool.Arrow && !useArrowBend)
            style.ArrowCurve = Tools.TryGetValue(Tool.Arrow, out var previous) ? previous.ArrowCurve : 0;
        Tools[mark.Tool] = style;
    }

    internal static void ResetGeometry(Mark mark)
    {
        mark.Shadow = ShadowSettings.Supports(mark.Tool)
            ? mark.Shadow?.Scale(ShadowSettings.DisplayScale(mark)) : null;
        mark.X = mark.Y = mark.EndX = mark.EndY = mark.Angle = 0;
        mark.ArrowCurve = mark.Tool == Tool.Arrow && mark.SourceBlockId == null ? Math.Clamp(mark.ArrowCurve, -1, 1) : 0;
        mark.Points.Clear(); mark.Transform = null; mark.ArrowControl1 = mark.ArrowControl2 = null;
        mark.ImagePng = null; mark.ImageAsset = null; mark.SourceBlockId = mark.TargetBlockId = null;
        mark.ReplacesUnderlay = false; mark.IsScreenshotLayer = false; mark.Number = 1;
    }

    public DrawingStyle CaptureStyle(string name, Mark? selected = null)
    {
        var style = new DrawingStyle { Name = DrawingStyle.NormalizeName(name), Tools = Appearance.Tools.ToDictionary(tool => tool, tool => Appearance.Copy(For(tool))) };
        if (selected != null && style.Tools.ContainsKey(selected.Tool)) style.Tools[selected.Tool] = Appearance.Copy(selected);
        return style;
    }
    public string? ValidateStyleName(string? name, Guid? except = null)
    {
        string value = DrawingStyle.NormalizeName(name);
        if (value.Length == 0) return "Enter a style name.";
        if (value.Length > 80) return "The style name is too long.";
        return Styles.Any(s => s.Id != except && StringComparer.OrdinalIgnoreCase.Equals(DrawingStyle.NormalizeName(s.Name), value)) ? "A style with this name already exists." : null;
    }
    public DrawingStyle SaveStyle(Guid? id, DrawingStyle draft)
    {
        string? error = ValidateStyleName(draft.Name, id); if (error != null) throw new ArgumentException(error);
        int index = id.HasValue ? Styles.FindIndex(s => s.Id == id) : -1;
        if (id.HasValue && index < 0) throw new InvalidOperationException("The style no longer exists.");
        var saved = draft.Clone(); saved.Id = id ?? Guid.NewGuid(); saved.Name = DrawingStyle.NormalizeName(saved.Name);
        if (index < 0) Styles.Add(saved); else Styles[index] = saved;
        SelectedStyleId = saved.Id; return saved;
    }
    public void UseStyle(DrawingStyle style)
    {
        foreach (var (tool, mark) in style.Tools) if (Appearance.Tools.Contains(tool)) Tools[tool] = Appearance.Copy(mark);
        SelectedStyleId = style.Id;
    }
    public void DeleteStyle(Guid id)
    {
        Styles.RemoveAll(s => s.Id == id); if (SelectedStyleId == id) SelectedStyleId = null;
    }

    public static Preferences Load(string path)
    {
        try
        {
            var preferences = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(path)) ?? new();
            preferences.OcrLanguage = NormalizeOcrLanguages(preferences.OcrLanguage);
            preferences.ExportFormat = preferences.ExportFormat == "JPEG" ? "JPEG" : "PNG";
            preferences.JpegQuality = Math.Clamp(preferences.JpegQuality, 1, 100);
            preferences.PaletteColors ??= [];
            return preferences;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temp, path, true);
    }
}
