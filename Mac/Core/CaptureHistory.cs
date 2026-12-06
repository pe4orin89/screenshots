using System.Globalization;

namespace Screenshots.Mac.Core;

public sealed class CaptureHistory(string folder)
{
    private const string Prefix = "capture-";
    public string Folder { get; } = Path.GetFullPath(folder);

    public sealed record Entry(string Name, DateTime CapturedAt)
    {
        public string Label => CapturedAt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
    }

    public Entry[] List() => Directory.Exists(Folder)
        ? new DirectoryInfo(Folder).EnumerateFiles(Prefix + "*.png")
            .OrderByDescending(file => file.Name, StringComparer.Ordinal)
            .Select(file => new Entry(file.Name, file.LastWriteTimeUtc)).ToArray()
        : [];

    public void Add(byte[] png, int limit)
    {
        Directory.CreateDirectory(Folder);
        string timestamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture);
        string path = Path.Combine(Folder, $"{Prefix}{timestamp}-{Guid.NewGuid():N}.png");
        string pending = path + ".tmp";
        try
        {
            File.WriteAllBytes(pending, png);
            File.Move(pending, path);
        }
        finally { File.Delete(pending); }
        Trim(limit);
    }

    public void Trim(int limit)
    {
        foreach (var entry in List().Skip(Math.Clamp(limit, 1, 1000))) Remove(entry);
    }

    public void Clear()
    {
        foreach (var entry in List()) Remove(entry);
    }

    public Stream Open(Entry entry) => File.OpenRead(PathFor(entry));
    public void Remove(Entry entry) => File.Delete(PathFor(entry));

    private string PathFor(Entry entry)
    {
        if (Path.GetFileName(entry.Name) != entry.Name || !entry.Name.StartsWith(Prefix, StringComparison.Ordinal) ||
            !entry.Name.EndsWith(".png", StringComparison.Ordinal))
            throw new ArgumentException("Invalid history entry.", nameof(entry));
        return Path.Combine(Folder, entry.Name);
    }
}
