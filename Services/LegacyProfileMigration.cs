using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Screenshots.Services;

public static class LegacyProfileMigration
{
    public static bool TryMigrate(string dataDirectory)
    {
        string target = Path.GetFullPath(dataDirectory);
        string? project = Path.GetDirectoryName(target);
        if (project == null || !Path.GetFileName(target).Equals("data", StringComparison.OrdinalIgnoreCase) || !(File.Exists(Path.Combine(project, "Screenshots.portable.json")) || File.Exists(Path.Combine(project, "Scrrenshot.portable.json")))) return false;
        if (Directory.Exists(target) && Directory.EnumerateFileSystemEntries(target).Any()) return false;
        string distribution = Path.Combine(project, "dist");
        if (!Directory.Exists(distribution)) return false;
        var candidates = new List<string> { Path.Combine(distribution, "data") };
        candidates.AddRange(Directory.EnumerateDirectories(distribution).Select(d => Path.Combine(d, "data")));
        DateTime Activity(string directory)
        {
            string[] files = { Path.Combine(directory, "settings.json"), Path.Combine(directory, "drafts", "current.json"), Path.Combine(directory, "workspace", "tabs.json") };
            return files.Where(File.Exists).Select(File.GetLastWriteTimeUtc).DefaultIfEmpty(DateTime.MinValue).Max();
        }
        string? source = candidates.Where(Directory.Exists).Where(d => (File.GetAttributes(d) & FileAttributes.ReparsePoint) == 0)
            .Where(d => Activity(d) > DateTime.MinValue).OrderByDescending(Activity).FirstOrDefault();
        if (source == null) return false;
        string staging = Path.Combine(project, "artifacts", "profile-migration-" + Guid.NewGuid().ToString("N"));
        string projectPrefix = Path.GetFullPath(project).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!Path.GetFullPath(staging).StartsWith(projectPrefix, StringComparison.OrdinalIgnoreCase) || !target.StartsWith(projectPrefix, StringComparison.OrdinalIgnoreCase)) throw new IOException(L.T("Некорректный путь переноса данных."));
        Directory.CreateDirectory(staging);
        string settings = Path.Combine(source, "settings.json");
        if (File.Exists(settings))
        {
            using var parsed = JsonDocument.Parse(File.ReadAllText(settings));
            File.Copy(settings, Path.Combine(staging, "settings.json"));
        }
        foreach (string folder in new[] { "drafts", "history", "workspace" })
        {
            string input = Path.Combine(source, folder);
            if (!Directory.Exists(input) || (File.GetAttributes(input) & FileAttributes.ReparsePoint) != 0) continue;
            string output = Path.Combine(staging, folder); Directory.CreateDirectory(output);
            foreach (string file in Directory.EnumerateFiles(input))
            {
                string extension = Path.GetExtension(file);
                if ((extension is ".png" or ".json" or ".bak") && (File.GetAttributes(file) & FileAttributes.ReparsePoint) == 0) File.Copy(file, Path.Combine(output, Path.GetFileName(file)));
            }
        }
        File.WriteAllText(Path.Combine(staging, "migration.json"), JsonSerializer.Serialize(new { source, migratedAt = DateTime.UtcNow }));
        // Source files remain intact; only the completed staging folder is published.
        if (Directory.Exists(target)) Directory.Delete(target, false);
        Directory.Move(staging, target);
        return true;
    }
}
