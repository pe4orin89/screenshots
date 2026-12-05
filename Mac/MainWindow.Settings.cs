using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Screenshots.Mac.Core;
using static Screenshots.Mac.Dialogs;

namespace Screenshots.Mac;

public sealed partial class MainWindow
{
    private static readonly (string Id, string Label)[] ThemeChoices =
        [("Blue", "Blue"), ("Graphite", "Graphite"), ("Light", "Light grey")];

    private async Task Settings()
    {
        var window = Dialogs.Window(this, "Settings", 530, 480);
        var languages = new[] { Words.T("System"), "English", "Русский", "Español", "Français", "Deutsch" };
        var codes = new string?[] { null, "en", "ru", "es", "fr", "de" };
        var language = new ComboBox
        {
            ItemsSource = languages,
            SelectedIndex = Math.Max(0, Array.IndexOf(codes, preferences.InterfaceLanguage))
        };
        var topmost = new CheckBox { Content = Words.T("Always on top"), IsChecked = preferences.AlwaysOnTop };
        var themePicker = new UniformGrid { Columns = ThemeChoices.Length };
        var themeCards = ThemeChoices.Select(choice => ThemeCard(choice.Id, choice.Label)).ToArray();
        foreach (var card in themeCards) themePicker.Children.Add(card);
        var appearance = new StackPanel { Spacing = 8 };
        appearance.Children.Add(Label("Theme"));
        appearance.Children.Add(themePicker);
        var general = new StackPanel { Spacing = 12, Children = { FormField("Interface language", language), topmost, appearance } };

        var shortcutError = InlineError();
        var shortcutInputs = new TextBox[CaptureShortcuts.Length];
        var capture = new StackPanel { Spacing = 10, Children = { Hint("Select a field and press the shortcut.") } };
        for (int i = 0; i < CaptureShortcuts.Length; i++)
        {
            string title = Words.T(CaptureShortcuts[i].Label);
            string scope = Words.T(IsGlobalShortcut(i) ? "Global" : "In editor only");
            var input = ShortcutRecorder(title, captureHotkeys[i].Text, () => shortcutError.IsVisible = false);
            shortcutInputs[i] = input;
            var field = FormField(title, input);
            var caption = field.Children[0];
            field.Children.RemoveAt(0);
            field.Children.Insert(0, new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Children = { caption, Hint(scope) }
            });
            capture.Children.Add(field);
        }
        capture.Children.Add(shortcutError);
        var reset = Button("Reset shortcuts", () =>
        {
            for (int i = 0; i < shortcutInputs.Length; i++) shortcutInputs[i].Text = CaptureShortcuts[i].DefaultGesture;
            shortcutError.IsVisible = false;
        });
        reset.HorizontalAlignment = HorizontalAlignment.Left;
        capture.Children.Add(reset);

        var ocrCodes = new[] { "eng+rus", "eng", "rus", "spa", "fra", "deu", "eng+rus+spa+fra+deu" };
        var ocr = new ComboBox
        {
            ItemsSource = new[] { "English + Русский", "English", "Русский", "Español", "Français", "Deutsch", Words.T("All five languages") },
            SelectedIndex = Math.Max(0, Array.IndexOf(ocrCodes, preferences.OcrLanguage))
        };
        var recognition = new StackPanel
        {
            Spacing = 10,
            Children = { FormField("OCR language", ocr), Hint("Used for recognising and replacing text. Recognition runs offline.") }
        };

        TabItem Page(string title, Control page) => new()
        {
            Header = Words.T(title),
            Content = new Border { Child = page, Padding = new Thickness(0, 14, 0, 0) }
        };
        var tabControl = new TabControl
        {
            Items = { Page("General", general), Page("Capture settings", capture), Page("Recognition", recognition) },
            SelectedIndex = 0
        };
        tabControl.Classes.Add("settings-tabs");

        var apply = Button("Apply", () =>
        {
            var parsed = ParseCaptureHotkeys(shortcutInputs.Select(input => input.Text).ToArray());
            if (parsed == null)
            {
                tabControl.SelectedIndex = 1;
                ShowError(shortcutError, "Use different shortcuts with Ctrl, Option or Command and a letter A–Z. Example: Ctrl+Option+S.");
                return;
            }
            preferences.CaptureHotkeys = parsed.Select(shortcut => shortcut.Text).ToArray();
            preferences.InterfaceLanguage = codes[Math.Max(0, language.SelectedIndex)];
            preferences.Theme = (string?)themeCards.FirstOrDefault(card => card.IsChecked == true)?.Tag ?? preferences.Theme;
            preferences.OcrLanguage = ocrCodes[Math.Max(0, ocr.SelectedIndex)];
            preferences.AlwaysOnTop = topmost.IsChecked == true;
            preferences.Save(PlatformServices.SettingsPath);
            Topmost = preferences.AlwaysOnTop;
            captureHotkeys = parsed;
            ApplyTheme();
            window.Close();
            if (Language.Resolve(Native.PreferredLanguage(), preferences.InterfaceLanguage) != Words.Current)
                Run(() => Message(this, "Interface language", "Restart Screenshots to apply the interface language."));
        });
        SetContent(window, tabControl, Row(Button("Cancel", () => window.Close()), apply));
        // Release existing shortcuts so macOS delivers those keys to the recorder.
        if (!StartupCheck.Active) Native.ss_hotkeys_stop();
        try { await window.ShowDialog(this); }
        finally
        {
            RegisterCaptureHotkeys();
            if (tray != null) tray.Menu = BuildTrayMenu();
        }
    }

    private RadioButton ThemeCard(string id, string label)
    {
        var sample = new EditorPalette(id);
        var composition = new Grid { RowDefinitions = new RowDefinitions("9,*,8") };
        var top = new Border { Background = sample["Surface"] };
        var accent = new Border { Background = sample["SaveButton"], Width = 12, Height = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 0, 5, 0), HorizontalAlignment = HorizontalAlignment.Right };
        top.Child = accent;
        var canvas = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#FFF5F7FA")), CornerRadius = new CornerRadius(2),
            Margin = new Thickness(16, 6)
        };
        var toolbar = new Border { Background = sample["Toolbar"] };
        Grid.SetRow(canvas, 1);
        Grid.SetRow(toolbar, 2);
        composition.Children.Add(top);
        composition.Children.Add(canvas);
        composition.Children.Add(toolbar);
        var preview = new Border
        {
            Child = composition, Height = 56, Width = 106, ClipToBounds = true, CornerRadius = new CornerRadius(6),
            Background = sample["Workspace"], BorderBrush = sample["Border"], BorderThickness = new Thickness(1)
        };
        var card = new RadioButton
        {
            Tag = id, GroupName = "editor-theme", IsChecked = preferences.Theme == id,
            Content = new StackPanel { Spacing = 5, Children = { preview, new TextBlock { Text = Words.T(label) } } },
            VerticalContentAlignment = VerticalAlignment.Bottom,
            Padding = new Thickness(0, 0, 4, 0)
        };
        AutomationProperties.SetName(card, Words.T(label));
        return card;
    }
}
