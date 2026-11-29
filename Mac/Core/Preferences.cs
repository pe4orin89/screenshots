using System.Text.Json;

namespace Screenshots.Mac.Core;

public sealed class Preferences
{
    public string? InterfaceLanguage { get; set; }
    public string Theme { get; set; } = "Blue";
    public string OcrLanguage { get; set; } = "eng+rus";
    public bool AlwaysOnTop { get; set; }
    public Dictionary<Tool, Mark> Tools { get; set; } = new();

    public Mark For(Tool tool)
    {
        if (!Tools.TryGetValue(tool, out var value))
        {
            value = new Mark { Tool = tool, Thickness = tool is Tool.Arrow or Tool.ProcessConnector ? 6 : 2 };
            if (tool == Tool.Step) { value.StepColorsSeparated = true; value.Color = "#FFFFFFFF"; value.Fill = "#FFEA6474"; }
            if (tool == Tool.ProcessBlock) { value.Fill = "#FFF0EDFF"; value.Color = "#FF7450BF"; value.ConnectorColor = "#FF7450BF"; value.FontSize = 22; }
            Tools[tool] = value;
        }
        var copy = value.Clone(); copy.Id = Guid.NewGuid(); copy.Tool = tool;
        ResetGeometry(copy);
        return copy;
    }

    public void SetDefault(Mark mark)
    {
        var style = mark.Clone(); ResetGeometry(style); Tools[mark.Tool] = style;
    }

    private static void ResetGeometry(Mark mark)
    {
        mark.X = mark.Y = mark.EndX = mark.EndY = mark.Angle = mark.ArrowCurve = 0;
        mark.Points.Clear(); mark.Transform = null; mark.ArrowControl1 = mark.ArrowControl2 = null;
        mark.ImagePng = null; mark.ImageAsset = null; mark.SourceBlockId = mark.TargetBlockId = null;
        mark.ReplacesUnderlay = false; mark.Number = 1;
    }

    public static Preferences Load(string path)
    {
        try { return JsonSerializer.Deserialize<Preferences>(File.ReadAllText(path)) ?? new(); }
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
