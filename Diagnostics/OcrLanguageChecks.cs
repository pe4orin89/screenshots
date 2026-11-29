using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using Screenshots.Services;

namespace Screenshots.Diagnostics;

public static class OcrLanguageChecks
{
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    public static void Run(string root, Action<string, Action> check)
    {
        check("OCR language choices persist independently of the interface and old profiles enable all five models", () =>
        {
            var store = new Storage(Path.Combine(root, "ocr-language-settings"));
            File.WriteAllText(Path.Combine(store.Root, "settings.json"), "{\"Language\":\"es\"}");
            Require(store.LoadSettings().OcrLanguages.SequenceEqual(OcrService.SupportedLanguages), "Old profile did not enable the bundled languages");
            store.SaveSettings(new AppSettings { Language = "de", OcrLanguages = new() { "FRA", "spa", "fra", "missing" } });
            var saved = store.LoadSettings();
            Require(saved.Language == "de" && saved.OcrLanguages.SequenceEqual(new[] { "spa", "fra" }), "OCR choice lost or tied to the interface");
            var previous = App.Settings.OcrLanguages;
            try
            {
                App.Settings.OcrLanguages = saved.OcrLanguages;
                string[] args = OcrService.StartInfo().ArgumentList.ToArray();
                Require(args[Array.IndexOf(args, "-l") + 1] == "spa+fra", "Saved subset was not passed to the bundled engine");
                App.Settings.OcrLanguages = new();
                Require(OcrService.LanguageArgument == "rus+eng+spa+fra+deu", "An empty legacy choice disabled OCR");
            }
            finally { App.Settings.OcrLanguages = previous; }
        });
        foreach (var sample in new[]
        {
            (Id: "rus", Culture: "ru-RU", Text: "Привет мир! Проверка русского текста.", Words: new[] { "Привет", "русского" }),
            (Id: "eng", Culture: "en-US", Text: "The quick brown fox jumps over the lazy dog.", Words: new[] { "quick", "brown" }),
            (Id: "spa", Culture: "es-ES", Text: "Español: mañana, corazón, información.", Words: new[] { "mañana", "corazón" }),
            (Id: "fra", Culture: "fr-FR", Text: "Français : été, élève, fenêtre, cœur.", Words: new[] { "élève", "fenêtre" }),
            (Id: "deu", Culture: "de-DE", Text: "Deutsch: Grüße, Straße, schön, Größe.", Words: new[] { "Grüße", "Straße" })
        })
        {
            check("Bundled " + sample.Id + " OCR recognises its alphabet in full-image and text-replacement modes", () =>
            {
                var previous = App.Settings.OcrLanguages;
                try
                {
                    App.Settings.OcrLanguages = new List<string> { sample.Id };
                    var image = ImageOperations.Render(1200, 180, dc =>
                    {
                        dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 1200, 180));
                        dc.DrawText(new FormattedText(sample.Text, CultureInfo.GetCultureInfo(sample.Culture), FlowDirection.LeftToRight, new Typeface("Segoe UI"), 40, Brushes.Black, 1), new Point(35, 60));
                    });
                    string full = OcrService.RecognizeAsync(image, Path.Combine(root, "ocr-language-cache")).GetAwaiter().GetResult();
                    var selection = OcrService.RecognizeSelectionAsync(image, CancellationToken.None).GetAwaiter().GetResult();
                    File.WriteAllText(Path.Combine(root, "ocr-" + sample.Id + ".txt"), full + "\n\nTSV: " + selection.Text);
                    foreach (string word in sample.Words)
                    {
                        Require(full.Contains(word, StringComparison.OrdinalIgnoreCase), "Full-image OCR lost " + word + ": " + full);
                        Require(selection.Text.Contains(word, StringComparison.OrdinalIgnoreCase), "Selection OCR lost " + word + ": " + selection.Text);
                    }
                    Require(!selection.Bounds.IsEmpty && selection.Confidence > 50, "Text replacement did not receive valid OCR bounds/confidence");
                }
                finally { App.Settings.OcrLanguages = previous; }
            });
        }
    }
}
