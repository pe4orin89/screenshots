using System;
using System.IO;
using Screenshots.Services;

namespace Screenshots.Diagnostics;

public static class DataLocationChecks
{
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    public static void Run(string root, Action<string, Action> check)
    {
        check("Screenshots branding retains legacy profile access without overwriting old settings", () =>
        {
            string directory = Path.Combine(root, "renamed-profile-" + Guid.NewGuid().ToString("N"));
            string app = Path.Combine(directory, "App"), profile = Path.Combine(directory, "Profile"); Directory.CreateDirectory(app);
            string portableConfig = Path.Combine(app, "Scrrenshot.portable.json");
            File.WriteAllText(portableConfig, "{\"dataDirectory\":\"portable-data\"}");
            Require(DataLocation.Resolve(app, Array.Empty<string>(), profile, DataLocation.EnsureWritable) == Path.Combine(app, "portable-data"), "Old portable configuration stopped working");
            var legacy = new Storage(Path.Combine(profile, "Scrrenshot", "data")); legacy.SaveSettings(new AppSettings { Theme = "graphite", JpegQuality = 81 });
            void Prepare(string path)
            {
                if (path.StartsWith(app, StringComparison.OrdinalIgnoreCase)) throw new UnauthorizedAccessException("Read-only app");
                DataLocation.EnsureWritable(path);
            }
            string selected = DataLocation.Resolve(app, Array.Empty<string>(), profile, Prepare);
            Require(selected == legacy.Root && new Storage(selected).LoadSettings().JpegQuality == 81, "Existing fallback profile was lost after rename");
            var canonical = new Storage(Path.Combine(profile, "Screenshots", "data")); canonical.SaveSettings(new AppSettings { JpegQuality = 88 });
            Require(DataLocation.Resolve(app, Array.Empty<string>(), profile, Prepare) == canonical.Root && legacy.LoadSettings().JpegQuality == 81, "Canonical profile did not take precedence or old settings were changed");
        });
        check("Denied portable storage uses the same writable user profile across installed versions", () =>
        {
            string directory = Path.Combine(root, "denied-storage-" + Guid.NewGuid().ToString("N"));
            string installed = Path.Combine(directory, "Program Files"), profile = Path.Combine(directory, "LocalAppData");
            string PrepareVersion(string version)
            {
                string app = Path.Combine(installed, version); Directory.CreateDirectory(app);
                File.WriteAllText(Path.Combine(app, "Screenshots.portable.json"), "{\"dataDirectory\":\"data\"}"); return app;
            }
            void Prepare(string path)
            {
                if (path.StartsWith(installed, StringComparison.OrdinalIgnoreCase)) throw new UnauthorizedAccessException("Read-only install directory");
                DataLocation.EnsureWritable(path);
            }
            string first = DataLocation.Resolve(PrepareVersion("0.8.1"), Array.Empty<string>(), profile, Prepare);
            string expected = Path.Combine(profile, "Screenshots", "data");
            Require(first == expected, "Denied install path did not fall back to LocalAppData");
            var storage = new Storage(first); storage.SaveSettings(new AppSettings { Theme = "light", JpegQuality = 83 });
            string second = DataLocation.Resolve(PrepareVersion("0.8.2"), Array.Empty<string>(), profile, Prepare);
            Require(second == first && new Storage(second).LoadSettings().Theme == "light" && new Storage(second).LoadSettings().JpegQuality == 83, "Update lost the fallback profile");
            Require(Directory.GetFiles(first, ".write-check-*", SearchOption.AllDirectories).Length == 0, "Write probes were not removed");
        });
        check("A blocked data path or workspace subfolder falls back without modifying the blocking file", () =>
        {
            foreach (string blocked in new[] { "data", Path.Combine("data", "workspace") })
            {
                string directory = Path.Combine(root, "blocked-storage-" + Guid.NewGuid().ToString("N"));
                string app = Path.Combine(directory, "App"), profile = Path.Combine(directory, "Profile"); Directory.CreateDirectory(app);
                File.WriteAllText(Path.Combine(app, "Screenshots.portable.json"), "{\"dataDirectory\":\"data\"}");
                string obstruction = Path.Combine(app, blocked); Directory.CreateDirectory(Path.GetDirectoryName(obstruction)!); File.WriteAllText(obstruction, "Keep this file");
                string selected = DataLocation.Resolve(app, Array.Empty<string>(), profile, DataLocation.EnsureWritable);
                Require(selected == Path.Combine(profile, "Screenshots", "data") && File.ReadAllText(obstruction) == "Keep this file", "Fallback modified existing files or selected the blocked directory");
                var storage = new Storage(selected); storage.SaveSettings(new AppSettings { Theme = "light" });
                Require(storage.LoadSettings().Theme == "light", "Fallback directory is not usable by Storage");
            }
        });
        check("Writable portable profiles and explicit data paths remain intact; unavailable paths report both locations", () =>
        {
            string directory = Path.Combine(root, "portable-storage-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
            string profile = Path.Combine(directory, "Profile");
            File.WriteAllText(Path.Combine(directory, "Screenshots.portable.json"), "{\"dataDirectory\":\"data\"}");
            string portable = Path.Combine(directory, "data"); Directory.CreateDirectory(portable); File.WriteAllText(Path.Combine(portable, "keep.txt"), "Keep my profile");
            Require(DataLocation.Resolve(directory, Array.Empty<string>(), profile, DataLocation.EnsureWritable) == portable && File.ReadAllText(Path.Combine(portable, "keep.txt")) == "Keep my profile", "Writable portable data moved or changed");
            string explicitPath = Path.Combine(directory, "Explicit");
            Require(DataLocation.Resolve(directory, new[] { "--data-dir", explicitPath }, profile, _ => throw new Exception("Explicit path must not be redirected")) == explicitPath, "Explicit data path was silently replaced");
            try { DataLocation.Resolve(directory, Array.Empty<string>(), profile, _ => throw new UnauthorizedAccessException()); throw new InvalidOperationException("An unavailable profile was accepted"); }
            catch (IOException ex) { Require(ex.Message.Contains(portable) && ex.Message.Contains(profile), "Error does not identify the unavailable directories"); }
        });
        check("Preparing a new portable directory still permits migration from an earlier version", () =>
        {
            string project = Path.Combine(root, "prepare-migration-" + Guid.NewGuid().ToString("N"));
            var old = new Storage(Path.Combine(project, "dist", "0.1.0", "data")); old.SaveSettings(new AppSettings { Theme = "light", JpegQuality = 79 });
            File.WriteAllText(Path.Combine(project, "Screenshots.portable.json"), "{\"dataDirectory\":\"data\"}");
            string app = Path.Combine(project, "dist", "0.8.2"); Directory.CreateDirectory(app);
            string selected = DataLocation.Resolve(app, Array.Empty<string>(), Path.Combine(project, "Profile"), DataLocation.EnsureWritable);
            Require(LegacyProfileMigration.TryMigrate(selected) && new Storage(selected).LoadSettings().JpegQuality == 79, "Write probes prevented legacy migration");
            Require(old.LoadSettings().Theme == "light", "Migration modified the previous profile");
        });
    }
}
