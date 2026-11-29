using System;
using System.IO;
using System.Security;
using System.Text.Json;

namespace Screenshots.Services;

public static class DataLocation
{
    public static string Resolve(string baseDirectory, string[] args)
    {
        string? local = Environment.GetEnvironmentVariable("LOCALAPPDATA");
        if (string.IsNullOrWhiteSpace(local)) local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Resolve(baseDirectory, args, local, EnsureWritable);
    }

    internal static string Resolve(string baseDirectory, string[] args, string localApplicationData, Action<string> ensureWritable)
    {
        int index = Array.IndexOf(args, "--data-dir");
        if (index >= 0 && index + 1 < args.Length) return Path.GetFullPath(args[index + 1]);
        string portable = PortableDirectory(baseDirectory);
        if (TryPrepare(portable, ensureWritable)) return portable;
        if (string.IsNullOrWhiteSpace(localApplicationData)) throw new IOException(L.T("Папка приложения недоступна для записи, а папка профиля пользователя не найдена."));
        string userData = Path.GetFullPath(Path.Combine(localApplicationData, "Screenshots", "data"));
        string legacy = Path.GetFullPath(Path.Combine(localApplicationData, "Scrrenshot", "data"));
        if (!Directory.Exists(userData) && (File.Exists(Path.Combine(legacy, "settings.json")) || File.Exists(Path.Combine(legacy, "workspace", "tabs.json"))) && TryPrepare(legacy, ensureWritable)) return legacy;
        if (TryPrepare(userData, ensureWritable)) return userData;
        throw new IOException(L.F("Не удалось открыть папку данных для записи.\n\nРядом с приложением: {0}\nВ профиле пользователя: {1}", portable, userData));
    }
    private static string PortableDirectory(string baseDirectory)
    {
        var directory = new DirectoryInfo(baseDirectory);
        for (int level = 0; directory != null && level <= 3; level++, directory = directory.Parent)
        {
            string config = Path.Combine(directory.FullName, "Screenshots.portable.json");
            if (!File.Exists(config)) config = Path.Combine(directory.FullName, "Scrrenshot.portable.json");
            if (!File.Exists(config)) continue;
            using var json = JsonDocument.Parse(File.ReadAllText(config));
            string name = json.RootElement.GetProperty("dataDirectory").GetString() ?? "data";
            return Path.GetFullPath(Path.Combine(directory.FullName, name));
        }
        return Path.GetFullPath(Path.Combine(baseDirectory, "data"));
    }
    private static bool TryPrepare(string directory, Action<string> ensureWritable)
    {
        try { ensureWritable(directory); return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException) { return false; }
    }
    internal static void EnsureWritable(string directory)
    {
        foreach (string folder in new[] { directory, Path.Combine(directory, "workspace"), Path.Combine(directory, "history"), Path.Combine(directory, "drafts"), Path.Combine(directory, "cache") })
        {
            // Leave a new profile empty until legacy migration has had a chance to populate it.
            if (folder != directory && !Directory.Exists(folder) && !File.Exists(folder)) continue;
            Directory.CreateDirectory(folder);
            string probe = Path.Combine(folder, ".write-check-" + Guid.NewGuid().ToString("N"));
            using var stream = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            stream.WriteByte(0);
        }
    }
}
