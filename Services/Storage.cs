using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Screenshots.Models;

namespace Screenshots.Services;

public sealed class AppSettings
{
    public string Theme { get; set; } = "blue";
    public string Language { get; set; } = Localization.DetectSystemLanguage();
    public List<string> OcrLanguages { get; set; } = new(OcrService.SupportedLanguages);
    public bool InspectorPinned { get; set; }
    public bool AlwaysOnTop { get; set; }
    public Dictionary<string, string> Hotkeys { get; set; } = new()
    {
        ["region"] = "Ctrl+Alt+S", ["window"] = "Ctrl+Alt+W", ["monitor"] = "Ctrl+Alt+D", ["last"] = "Ctrl+Alt+R"
    };
    public int JpegQuality { get; set; } = 92;
    public string DefaultFormat { get; set; } = "PNG";
    public string SaveDirectory { get; set; } = "";
    public bool CloseToTray { get; set; } = true;
    public bool StartWithWindows { get; set; }
    public bool KeepHistory { get; set; } = true;
    public int HistoryLimit { get; set; } = 100;
    public Rect? LastRegion { get; set; }
    public List<SavedTextStyle> TextStyles { get; set; } = new();
    public Guid? LastSelectedStyleId { get; set; }
    public List<string> PaletteColors { get; set; } = new();
    public DrawingDefaults? DrawingDefaults { get; set; }
}

public sealed class DraftMetadata
{
    public string? CanvasColor { get; set; }
    public string ImageFile { get; set; } = "";
    public List<Annotation> Objects { get; set; } = new();
    public DateTime SavedAt { get; set; } = DateTime.Now;
}

public sealed class HistoryItem
{
    public string Path { get; init; } = "";
    public string Name => System.IO.Path.GetFileNameWithoutExtension(Path);
    public string Date => File.GetLastWriteTime(Path).ToString("dd.MM.yyyy  HH:mm", CultureInfo.InvariantCulture);
    public override string ToString() => Date + "  ·  " + Name;
}

public sealed class Storage
{
    public string Root { get; }
    public string HistoryDirectory => Path.Combine(Root, "history");
    public string DraftDirectory => Path.Combine(Root, "drafts");
    public string CacheDirectory => Path.Combine(Root, "cache");
    public WorkspaceStore Workspace { get; }
    private readonly JsonSerializerOptions _json = new() { WriteIndented = true };
    public Storage(string root)
    {
        Root = Path.GetFullPath(root);
        foreach (string dir in new[] { Root, HistoryDirectory, DraftDirectory, CacheDirectory }) Directory.CreateDirectory(dir);
        Workspace = new WorkspaceStore(Path.Combine(Root, "workspace"), Log);
    }
    public AppSettings LoadSettings()
    {
        try
        {
            string path = Path.Combine(Root, "settings.json");
            var settings = File.Exists(path) ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), _json) ?? new() : new AppSettings();
            settings.JpegQuality = Math.Clamp(settings.JpegQuality, 1, 100);
            settings.HistoryLimit = Math.Clamp(settings.HistoryLimit, 1, 1000);
            settings.Theme = ThemeService.NormalizeId(settings.Theme);
            settings.Language = Localization.NormalizeId(settings.Language);
            settings.OcrLanguages = OcrService.NormalizeLanguages(settings.OcrLanguages).ToList();
            settings.Hotkeys ??= new AppSettings().Hotkeys;
            settings.TextStyles ??= new();
            TextStyleService.NormalizeExisting(settings);
            return settings;
        }
        catch (Exception ex) { Log(ex); return new(); }
    }
    public void SaveSettings(AppSettings settings) => AtomicWrite(Path.Combine(Root, "settings.json"), JsonSerializer.Serialize(settings, _json));
    public static void SaveImage(BitmapSource image, string path, int jpegQuality = 92)
    {
        BitmapEncoder encoder = Path.GetExtension(path).Equals(".jpg", StringComparison.OrdinalIgnoreCase) || Path.GetExtension(path).Equals(".jpeg", StringComparison.OrdinalIgnoreCase)
            ? new JpegBitmapEncoder { QualityLevel = Math.Clamp(jpegQuality, 1, 100) } : new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }
    public static BitmapSource LoadImage(string path)
    {
        using var file = File.OpenRead(path);
        var decoder = BitmapDecoder.Create(file, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var frame = decoder.Frames[0];
        // Canvas coordinates are physical pixels, independent of PNG DPI metadata.
        var converted = new FormatConvertedBitmap(frame, PixelFormats.Pbgra32, null, 0);
        int stride = converted.PixelWidth * 4;
        byte[] bytes = new byte[stride * converted.PixelHeight];
        converted.CopyPixels(bytes, stride, 0);
        var result = BitmapSource.Create(converted.PixelWidth, converted.PixelHeight, 96, 96, PixelFormats.Pbgra32, null, bytes, stride);
        result.Freeze();
        return result;
    }
    public void AddHistory(BitmapSource image, int limit)
    {
        SaveImage(image, Path.Combine(HistoryDirectory, DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss_fff") + "_" + Guid.NewGuid().ToString("N")[..4] + ".png"));
        foreach (var old in new DirectoryInfo(HistoryDirectory).EnumerateFiles("*.png").OrderByDescending(f => f.LastWriteTimeUtc).Skip(Math.Clamp(limit, 1, 1000))) old.Delete();
    }
    public List<HistoryItem> History() => Directory.EnumerateFiles(HistoryDirectory, "*.png").OrderByDescending(File.GetLastWriteTimeUtc).Select(path => new HistoryItem { Path = path }).ToList();
    public void ClearHistory()
    {
        foreach (var item in History()) File.Delete(item.Path);
    }
    public bool HasDraft => File.Exists(Path.Combine(DraftDirectory, "current.json"));
    public void SaveDraft(BitmapSource image, IEnumerable<Annotation> objects)
    {
        // Publish metadata only after its unique immutable image is completely written.
        string name = "image-" + Guid.NewGuid().ToString("N") + ".png";
        SaveImage(image, Path.Combine(DraftDirectory, name));
        var metadata = new DraftMetadata { ImageFile = name, Objects = AnnotationAssets.Prepare(objects, (asset, bytes) => AnnotationAssets.WriteFile(DraftDirectory, asset, bytes)) };
        AtomicWrite(Path.Combine(DraftDirectory, "current.json"), JsonSerializer.Serialize(metadata, _json));
        foreach (string old in Directory.EnumerateFiles(DraftDirectory, "image-*.png")) if (Path.GetFileName(old) != name) File.Delete(old);
    }
    public DocumentSnapshot? LoadDraft()
    {
        if (!HasDraft) return null;
        var draft = JsonSerializer.Deserialize<DraftMetadata>(File.ReadAllText(Path.Combine(DraftDirectory, "current.json")), _json);
        if (draft == null || string.IsNullOrWhiteSpace(draft.ImageFile) || Path.GetFileName(draft.ImageFile) != draft.ImageFile) return null;
        return new DocumentSnapshot { Image = LoadImage(Path.Combine(DraftDirectory, draft.ImageFile)), Objects = AnnotationAssets.Restore(draft.Objects ?? new(), name => File.ReadAllBytes(Path.Combine(DraftDirectory, name))) };
    }
    public long CacheBytes => Directory.EnumerateFiles(CacheDirectory, "*", SearchOption.AllDirectories).Sum(p => new FileInfo(p).Length);
    public void ClearCache()
    {
        foreach (string path in Directory.EnumerateFiles(CacheDirectory)) { try { File.Delete(path); } catch (IOException) { } }
    }
    public void Log(Exception ex)
    {
        try { File.AppendAllText(Path.Combine(Root, "errors.log"), DateTime.Now.ToString("s") + " " + ex + Environment.NewLine); } catch { }
    }
    private static void AtomicWrite(string path, string text)
    {
        string temporary = path + ".tmp";
        File.WriteAllText(temporary, text);
        File.Move(temporary, path, true);
    }
}
