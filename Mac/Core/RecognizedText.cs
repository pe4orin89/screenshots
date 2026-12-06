using System.Globalization;

namespace Screenshots.Mac.Core;

public sealed record RecognizedText(string Text, Box? Bounds)
{
    public static RecognizedText FromTsv(string tsv, double scaleX, double scaleY)
    {
        var lines = new List<List<string>>();
        string? previousLine = null;
        double left = double.PositiveInfinity, top = double.PositiveInfinity, right = 0, bottom = 0;
        foreach (string row in tsv.Split('\n'))
        {
            string[] fields = row.TrimEnd('\r').Split('\t', 12);
            if (fields.Length != 12 || fields[0] != "5" || string.IsNullOrWhiteSpace(fields[11])) continue;
            if (!Number(fields[6], out int x) || !Number(fields[7], out int y) ||
                !Number(fields[8], out int width) || !Number(fields[9], out int height) || width < 1 || height < 1) continue;
            string line = string.Join(':', fields[1..5]);
            if (line != previousLine) lines.Add(new());
            lines[^1].Add(fields[11]);
            previousLine = line;
            left = Math.Min(left, x / scaleX);
            top = Math.Min(top, y / scaleY);
            right = Math.Max(right, (x + (double)width) / scaleX);
            bottom = Math.Max(bottom, (y + (double)height) / scaleY);
        }
        return new(string.Join('\n', lines.Select(words => string.Join(' ', words))),
            lines.Count == 0 ? null : new Box(left, top, right - left, bottom - top));
    }

    private static bool Number(string text, out int value) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);
}
