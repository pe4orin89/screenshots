using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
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
        var loginState = Native.LoginStatus();
        bool loginEnabled = loginState is Native.LoginItemStatus.Enabled or Native.LoginItemStatus.RequiresApproval;
        var login = new CheckBox { Content = Words.T("Open at login"), IsChecked = loginEnabled, IsEnabled = !StartupCheck.Active };
        var loginHint = Hint("Approve Screenshots in Login Items & Extensions.");
        loginHint.IsVisible = loginState == Native.LoginItemStatus.RequiresApproval;
        var loginError = InlineError();
        login.IsCheckedChanged += (_, _) => loginError.IsVisible = false;
        var themePicker = new UniformGrid { Columns = ThemeChoices.Length };
        var themeCards = ThemeChoices.Select(choice => ThemeCard(choice.Id, choice.Label)).ToArray();
        foreach (var card in themeCards) themePicker.Children.Add(card);
        var appearance = new StackPanel { Spacing = 8 };
        appearance.Children.Add(Label("Theme"));
        appearance.Children.Add(themePicker);
        var general = new StackPanel { Spacing = 12, Children = { FormField("Interface language", language), topmost, login, loginHint, loginError, appearance } };

        var shortcutError = InlineError();
        var shortcutInputs = new TextBox[CaptureShortcuts.Length];
        var capture = new StackPanel
        {
            Spacing = 10, Children = { Hint("Press a shortcut or press Delete to disable it.") }
        };
        for (int i = 0; i < CaptureShortcuts.Length; i++)
        {
            string title = Words.T(CaptureShortcuts[i].Mode == "window" ? "Active window" : CaptureShortcuts[i].Label);
            var existing = mainEditor.captureHotkeys[i].Text;
            string scope = Words.T(existing.Length == 0 ? "Disabled" : IsGlobalShortcut(i) ? "Global" : "In editor only");
            var input = ShortcutRecorder(title, existing, () => shortcutError.IsVisible = false);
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

        var ocrLanguages = new[] { "English", "Русский", "Español", "Français", "Deutsch" };
        var selectedOcr = preferences.OcrLanguage.Split('+');
        var choices = new UniformGrid { Columns = 2, RowSpacing = 6 };
        var ocrInputs = Preferences.OcrCodes.Select((code, index) => new CheckBox
        {
            Content = ocrLanguages[index], Tag = code, IsChecked = selectedOcr.Contains(code)
        }).ToArray();
        foreach (var input in ocrInputs) choices.Children.Add(input);
        var recognitionError = InlineError();
        foreach (var input in ocrInputs) input.IsCheckedChanged += (_, _) => recognitionError.IsVisible = false;
        var recognition = new StackPanel
        {
            Spacing = 10,
            Children = { Label("OCR languages"), choices, recognitionError,
                Hint("Used for recognising and replacing text. Recognition runs offline.") }
        };

        var exportFormat = new ComboBox { ItemsSource = new[] { "PNG", "JPEG" }, SelectedItem = preferences.ExportFormat };
        var (qualityControl, quality) = NumberSlider("JPEG quality", preferences.JpegQuality, 1, 100);
        var formatError = InlineError();
        quality.TextChanged += (_, _) => formatError.IsVisible = false;
        var dataPath = new TextBox { Text = PlatformServices.Profile, IsReadOnly = true, TextWrapping = TextWrapping.Wrap };
        var files = new StackPanel
        {
            Spacing = 10, Children = { FormField("Default export format", exportFormat), qualityControl, formatError,
                Label("Data folder"), dataPath, Button("Open data folder", () => Run(() => OpenDataFolder())) }
        };

        var keepHistory = new CheckBox { Content = Words.T("Keep screenshot history"), IsChecked = preferences.KeepHistory };
        var historyLimit = Number(Math.Clamp(preferences.HistoryLimit, 1, 1000));
        var historyError = InlineError();
        historyLimit.TextChanged += (_, _) => historyError.IsVisible = false;
        var historyOptions = new StackPanel
        {
            Spacing = 10,
            Children = { keepHistory, FormField("History limit", historyLimit),
                Hint("The history limit applies to 1–1000 screenshots. Open tabs are saved separately."), historyError }
        };

        TabItem Page(string title, Control page) => new()
        {
            Header = Words.T(title),
            Content = new Border { Child = page, Padding = new Thickness(0, 14, 0, 0) }
        };
        var tabControl = new TabControl
        {
            Items = { Page("General", general), Page("Capture settings", capture), Page("Recognition", recognition),
                Page("History", historyOptions), Page("Files", files) },
            SelectedIndex = 0
        };
        tabControl.Classes.Add("settings-tabs");

        var apply = Button("Apply", () =>
        {
            var parsed = ParseCaptureHotkeys(shortcutInputs.Select(input => input.Text).ToArray());
            if (parsed == null)
            {
                tabControl.SelectedIndex = 1;
                ShowError(shortcutError, "Use unique shortcuts with Ctrl, Option or Command and a letter or number. Function keys also work.");
                return;
            }
            if (!TryRead(historyLimit, 1, 1000, out double limit) || limit != Math.Truncate(limit))
            {
                tabControl.SelectedIndex = 3;
                ShowError(historyError, "Enter a whole number from 1 to 1000.");
                return;
            }
            var ocrCodes = ocrInputs.Where(input => input.IsChecked == true).Select(input => (string)input.Tag!).ToArray();
            if (ocrCodes.Length == 0)
            {
                tabControl.SelectedIndex = 2;
                ShowError(recognitionError, "Select at least one OCR language.");
                return;
            }
            if (!TryRead(quality, 1, 100, out double jpegQuality) || jpegQuality != Math.Truncate(jpegQuality))
            {
                tabControl.SelectedIndex = 4;
                ShowError(formatError, "Enter a whole number from 1 to 100.");
                return;
            }
            bool startAtLogin = login.IsChecked == true;
            if (!StartupCheck.Active && startAtLogin != loginEnabled)
            {
                if (Native.SetLoginItem(startAtLogin) is string failure)
                {
                    tabControl.SelectedIndex = 0;
                    ShowError(loginError, failure);
                    return;
                }
                loginEnabled = startAtLogin;
                if (Native.LoginStatus() == Native.LoginItemStatus.RequiresApproval)
                    Run(() => Message(this, "Open at login", Words.T("Approve Screenshots in Login Items & Extensions.")));
            }
            preferences.CaptureHotkeys = parsed.Select(shortcut => shortcut.Text).ToArray();
            preferences.InterfaceLanguage = codes[Math.Max(0, language.SelectedIndex)];
            preferences.Theme = (string?)themeCards.FirstOrDefault(card => card.IsChecked == true)?.Tag ?? preferences.Theme;
            preferences.OcrLanguage = string.Join('+', ocrCodes);
            preferences.ExportFormat = (string?)exportFormat.SelectedItem == "JPEG" ? "JPEG" : "PNG";
            preferences.JpegQuality = (int)jpegQuality;
            preferences.AlwaysOnTop = topmost.IsChecked == true;
            preferences.KeepHistory = keepHistory.IsChecked == true;
            preferences.HistoryLimit = (int)limit;
            preferences.Save(PlatformServices.SettingsPath);
            mainEditor.captureHotkeys = parsed;
            ApplyEditorAppearance();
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
            mainEditor.RefreshTrayMenu();
        }
    }

    private static async Task OpenDataFolder()
    {
        Directory.CreateDirectory(PlatformServices.Profile);
        var launch = new ProcessStartInfo("/usr/bin/open") { UseShellExecute = false };
        launch.ArgumentList.Add(PlatformServices.Profile);
        using var process = Process.Start(launch) ?? throw new IOException("Cannot open the data folder.");
        await process.WaitForExitAsync();
        if (process.ExitCode != 0) throw new IOException("Cannot open the data folder.");
    }

    private RadioButton ThemeCard(string id, string label)
    {
        var sample = new EditorPalette(id);
        Border Chip(string colour, double width, double height, HorizontalAlignment alignment) => new()
        {
            Width = width, Height = height, HorizontalAlignment = alignment, VerticalAlignment = VerticalAlignment.Center,
            CornerRadius = new CornerRadius(height / 2), Background = sample[colour], Margin = new Thickness(5, 0)
        };

        var composition = new Grid { RowDefinitions = new RowDefinitions("12,*,9"), Background = sample["Workspace"] };
        var top = new Grid
        {
            Background = sample["Surface"], Children = {
                Chip("CaptureButton", 20, 6, HorizontalAlignment.Left),
                Chip("SaveButton", 16, 6, HorizontalAlignment.Right) }
        };
        var canvas = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#F5F7FA")), CornerRadius = new CornerRadius(2),
            Margin = new Thickness(24, 12, 24, 5)
        };
        var island = Chip("Card", 50, 8, HorizontalAlignment.Center);
        island.VerticalAlignment = VerticalAlignment.Top;
        island.Margin = new Thickness(0, 2, 0, 0);
        island.Child = Chip("SaveButton", 5, 5, HorizontalAlignment.Left);
        var toolbar = new Border { Background = sample["Toolbar"], Child = Chip("Muted", 18, 3, HorizontalAlignment.Right) };
        Grid.SetRow(canvas, 1);
        Grid.SetRow(island, 1);
        Grid.SetRow(toolbar, 2);
        composition.Children.Add(top);
        composition.Children.Add(canvas);
        composition.Children.Add(island);
        composition.Children.Add(toolbar);
        var preview = new Border
        {
            Child = composition, Height = 70, ClipToBounds = true, CornerRadius = new CornerRadius(9),
            BorderBrush = sample["Divider"], BorderThickness = new Thickness(1)
        };
        var outline = new Border
        {
            Child = preview, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(13), Padding = new Thickness(2)
        };
        var caption = new TextBlock { Text = Words.T(label), TextAlignment = TextAlignment.Center, FontSize = 12 };
        var check = new EditorIcon("check", 14);
        check.SetValue(EditorIcon.ForegroundProperty, Palette["Accent"]);
        var row = CompactRow(check, caption);
        row.HorizontalAlignment = HorizontalAlignment.Center;
        var card = new RadioButton
        {
            Tag = id, GroupName = "editor-theme", IsChecked = preferences.Theme == id,
            HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(3, 0),
            Template = new FuncControlTemplate<RadioButton>((_, _) => new StackPanel
            {
                Background = Brushes.Transparent, Spacing = 6, Children = { outline, row }
            })
        };
        void RefreshChoice()
        {
            bool selected = card.IsChecked == true;
            check.IsVisible = selected;
            outline.BorderBrush = selected ? Palette["Accent"] : card.IsPointerOver ? Palette["Border"] : Brushes.Transparent;
            caption.Foreground = selected ? Palette["Accent"] : Palette["Text"];
            caption.FontWeight = selected ? FontWeight.SemiBold : FontWeight.Regular;
        }
        card.IsCheckedChanged += (_, _) => RefreshChoice();
        card.PointerEntered += (_, _) => RefreshChoice();
        card.PointerExited += (_, _) => RefreshChoice();
        RefreshChoice();
        AutomationProperties.SetName(card, Words.T(label));
        return card;
    }
}
