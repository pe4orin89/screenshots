using System;
using System.Globalization;
using System.IO;
using Screenshots.Services;

namespace Screenshots.Diagnostics;

public static class StartupLanguageChecks
{
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    public static void Run(string root, Action<string, Action> check)
    {
        check("First-run language matches supported Windows display languages and regional variants", () =>
        {
            foreach (var (culture, expected) in new[] { ("ru-RU", "ru"), ("en-US", "en"), ("en-GB", "en"), ("es-ES", "es"), ("es-MX", "es"), ("fr-FR", "fr"), ("fr-CA", "fr"), ("de-DE", "de"), ("de-AT", "de") })
            {
                ushort lang = (ushort)CultureInfo.GetCultureInfo(culture).LCID;
                Require(L.DetectSystemLanguage(() => lang) == expected, "Unsupported regional mapping: " + culture);
            }
        });
        check("Unsupported, missing and failed Windows language detection fall back to English", () =>
        {
            foreach (var culture in new[] { "ja-JP", "it-IT", "tr-TR", "ar-SA" })
                Require(L.DetectSystemLanguage(() => (ushort)CultureInfo.GetCultureInfo(culture).LCID) == "en", "Unsupported locale did not fall back: " + culture);
            Require(L.DetectSystemLanguage(() => 0) == "en" && L.DetectSystemLanguage(() => throw new InvalidOperationException()) == "en", "Unavailable system language did not fall back");
            Require(L.NormalizeId(null) == "en" && L.NormalizeId("unknown") == "en", "Invalid stored language did not fall back");
        });
        check("New settings use the Windows user language independently of the application's active culture", () =>
        {
            string previous = L.CurrentId;
            try
            {
                string expected = L.DetectSystemLanguage();
                foreach (string active in new[] { "ru", "en", "de" })
                {
                    L.Apply(active); Require(new AppSettings().Language == expected, "Application culture changed the detected Windows language");
                }
                var store = new Storage(Path.Combine(root, "first-launch-language"));
                Require(store.LoadSettings().Language == expected, "Missing settings do not use the Windows language");
                File.WriteAllText(Path.Combine(store.Root, "settings.json"), "{\"Theme\":\"light\"}");
                Require(store.LoadSettings().Language == expected, "A missing Language property does not use the Windows language");
                File.WriteAllText(Path.Combine(store.Root, "settings.json"), "not valid JSON");
                Require(store.LoadSettings().Language == expected, "Damaged settings do not use the detected language");
            }
            finally { L.Apply(previous); }
        });
        check("Every saved interface-language choice overrides automatic Windows detection on reload", () =>
        {
            var store = new Storage(Path.Combine(root, "manual-language-priority"));
            foreach (string chosen in new[] { "ru", "en", "es", "fr", "de" })
            {
                store.SaveSettings(new AppSettings { Language = chosen });
                Require(store.LoadSettings().Language == chosen, "Saved language was reset to the Windows language: " + chosen);
            }
            File.WriteAllText(Path.Combine(store.Root, "settings.json"), "{\"Language\":null}");
            Require(store.LoadSettings().Language == "en", "Invalid explicit preference did not fall back to English");
        });
    }
}
