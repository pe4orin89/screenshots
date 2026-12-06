using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Screenshots.Models;
using Screenshots.Services;
using Screenshots.Views;

namespace Screenshots.Diagnostics;

public static class LocalizationChecks
{
    public static int Run(string root)
    {
        string languageId = L.CurrentId;
        var results = new List<object>(); int failed = 0;
        void Check(string name, Action action)
        { try { action(); results.Add(new { name, passed = true, error = "" }); } catch (Exception ex) { failed++; results.Add(new { name, passed = false, error = ex.ToString() }); } }
        void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
        bool Russian(string text) => text.Any(c => c is >= '\u0400' and <= '\u04ff');
        void Translated(FrameworkElement content)
        {
            foreach (var node in new[] { content }.Concat(Descendants(content).OfType<FrameworkElement>()))
            {
                var texts = new List<string>();
                if (node is TextBlock text) texts.Add(text.Text);
                if (node is TextBox input) texts.Add(input.Text);
                if (node is ContentControl control && control.Content is string caption) texts.Add(caption);
                if (node.ToolTip is string tip) texts.Add(tip);
                foreach (string value in texts)
                {
                    string cleaned = value.Replace(App.Store.Root, "").Replace("Русский", "");
                    Require(!Russian(cleaned), "Untranslated UI text: " + value);
                }
            }
        }
        Check("Interface resources cover captions and preserve user-supplied text", () =>
        {
            var strings = L.Strings(languageId);
            Require(L.CurrentId is "en" or "es" or "fr" or "de" && strings.Count >= 390, "Interface resources missing");
            Require(strings.All(pair => !Russian(pair.Value)), "Russian text in translated resources");
            Require(L.EnglishStrings.Keys.All(strings.ContainsKey), "Translated resource keys missing");
            string value = "Пользовательский текст";
            Require(L.F("Сохранено: {0}", value) == (languageId switch { "es" => "Guardado: ", "fr" => "Enregistré : ", "de" => "Gespeichert: ", _ => "Saved: " }) + value, "Formatting translated user text");
            App.Store.SaveSettings(new AppSettings { Language = languageId }); Require(App.Store.LoadSettings().Language == languageId, "Interface language was not saved");
        });
        Check("Translated editor and menus fit the compact layout", () =>
        {
            var window = new MainWindow(true, true);
            try
            {
                window.PrepareRenderPreview(CompactLayoutChecks.Sample(), EditorTool.Text);
                var content = (FrameworkElement)window.Content;
                foreach (var size in new[] { new Size(1000, 560), new Size(1420, 900) })
                {
                    Layout(content, size); Translated(content); Require(window.Title == L.F("Скриншоты {0} — редактор снимков", App.DisplayVersion), "Window title or version is incorrect");
                    var commands = (Grid)((Border)window.FindName("CommandsBar")).Child;
                    var left = (FrameworkElement)commands.Children[0]; Require(left.DesiredSize.Width <= left.ActualWidth + 1, "English header overlaps");
                }
                foreach (string name in new[] { "CaptureMenuButton", "ImageMenuButton", "MoreMenuButton" })
                {
                    var button = (Button)window.FindName(name);
                    foreach (var menu in button.ContextMenu.Items.OfType<MenuItem>()) if (menu.Header is string header) Require(!Russian(header), "Untranslated menu: " + header);
                }
                foreach (string name in new[] { "ColorPopup", "ShapePopup", "StylesPopup", "TransformPopup", "LayersPopup", "CanvasPopup", "TextOptionsPopup" })
                {
                    var popup = (System.Windows.Controls.Primitives.Popup)window.FindName(name); var child = (FrameworkElement)popup.Child;
                    Layout(child, new Size(310, 540)); Translated(child);
                }
                Save(content, new Size(1420, 900), Path.Combine(root, "editor-" + languageId + ".png"));
                if (languageId == "en")
                {
                    var size = new Size(1420, 900);
                    string previousTheme = ThemeService.CurrentId;
                    try
                    {
                        foreach (var theme in ThemeService.Choices)
                        {
                            ThemeService.Apply(theme.Id);
                            Layout(content, size);
                            Save(content, size, Path.Combine(root, $"editor-{theme.Id}-en.png"));
                        }
                    }
                    finally { ThemeService.Apply(previousTheme); }
                }
                var detached = window.DetachTab(window.HostedTabs.First().Id, false);
                try { Require(detached != null, "Cannot detach in translated UI"); Layout((FrameworkElement)detached!.Content, new Size(1000, 560)); Translated((FrameworkElement)detached.Content); }
                finally { detached?.DisposeRenderPreview(); }
            }
            finally { window.DisposeRenderPreview(); }
        });
        Check("Translated settings and modal windows contain translated controls", () =>
        {
            var input = new Screenshots.Models.PrototypeInput(SelfTest.MakeSample(400, 180), new Int32Rect(40, 50, 240, 50), new Point());
            var windows = new Window[] { new SettingsWindow(new()), new ResizeDialog(1843, 1117), new InputDialog("Style", "Name", "Example"), new StyleEditorDialog(new SavedTextStyle { Name = "Example" }, true), new StyleEditorDialog(new SavedTextStyle { Name = "Existing" }, false), new TextResultWindow("Recognised text"), new StitchWindow(), new ColorPickerDialog(Colors.Navy), new PrototypeDialog(input, false), new PrototypeDialog(input, true), new HelpWindow() };
            try
            {
                foreach (var window in windows)
                {
                    var content = (FrameworkElement)window.Content; var size = window is SettingsWindow ? new Size(740, 780) : new Size(700, 600);
                    Layout(content, size); Translated(content); Require(!Russian(window.Title), "Untranslated modal title");
                    if (window is StyleEditorDialog)
                    {
                        var tools = Descendants(content).OfType<ComboBox>().Single(combo => combo.Name == "StyleToolInput");
                        for (int index = 0; index < tools.Items.Count; index++)
                        {
                            tools.SelectedIndex = index;
                            Layout(content, size);
                            Translated(content);
                        }
                    }
                    if (window is SettingsWindow)
                    {
                        var language = Descendants(content).OfType<ComboBox>().Single(combo => combo.Name == "LanguageCombo");
                        Require(language.SelectedItem.ToString() == L.Choices.Single(choice => choice.Id == languageId).Name, "Language choice shows an internal type name");
                        Require(ThemeService.Choices[0].ToString() == L.T("Синяя"), "Theme choice shows an internal type name");
                        Save(content, size, Path.Combine(root, "settings-" + languageId + ".png"));
                    }
                }
                Require(HotkeyService.Actions.Values.All(value => !Russian(value)), "Untranslated shortcut labels");
                Require(HelpContent.Create().All(section => !Russian(section.Title) && section.Entries.All(row => !Russian(row.Title + row.Detail + row.Shortcut))), "Untranslated help section");
                Require(ThemeService.Choices.All(theme => !Russian(theme.Name)), "Untranslated theme names");
            }
            finally { foreach (var window in windows) window.Close(); }
        });
        Check("Translated interface recognises Russian and English using the same bundled OCR", () =>
        {
            var demo = ImageOperations.Render(900, 300, dc =>
            {
                dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 900, 300));
                dc.DrawText(new FormattedText("HELLO SCREENSHOT", L.Culture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 38, Brushes.Black, 1), new Point(40, 45));
                dc.DrawText(new FormattedText("Привет, скриншоты!", L.Culture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 38, Brushes.Black, 1), new Point(40, 120));
            });
            string recognised = OcrService.RecognizeAsync(demo, Path.Combine(root, "OCR — кэш")).GetAwaiter().GetResult();
            File.WriteAllText(Path.Combine(root, "ocr-en-result.txt"), recognised);
            Require(recognised.Contains("HELLO", StringComparison.OrdinalIgnoreCase) && recognised.Contains("скриншоты", StringComparison.OrdinalIgnoreCase), "Changing the interface language changed OCR languages");
        });
        File.WriteAllText(Path.Combine(root, "language-checks.json"), JsonSerializer.Serialize(new { language = L.CurrentId, passed = results.Count - failed, failed, checks = results }, new JsonSerializerOptions { WriteIndented = true }));
        return failed == 0 ? 0 : 1;
    }
    private static void Layout(FrameworkElement content, Size size) { content.Measure(size); content.Arrange(new Rect(size)); content.UpdateLayout(); }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) { var child = VisualTreeHelper.GetChild(root, i); yield return child; foreach (var nested in Descendants(child)) yield return nested; } }
    private static void Save(FrameworkElement content, Size size, string path)
    {
        var bitmap = new RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, PixelFormats.Pbgra32);
        var background = new DrawingVisual(); using (var dc = background.RenderOpen()) dc.DrawRectangle((Brush)Application.Current.FindResource("BackgroundBrush"), null, new Rect(size));
        bitmap.Render(background); bitmap.Render(content); bitmap.Freeze(); Storage.SaveImage(bitmap, path);
    }
}
