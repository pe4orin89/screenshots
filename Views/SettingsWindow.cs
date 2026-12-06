using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Screenshots.Services;

namespace Screenshots.Views;

public sealed class SettingsWindow : Window
{
    public SettingsWindow(List<HotkeyStatus> statuses)
    {
        DialogUi.Configure(this, L.T("Настройки"), 740, 820);
        var settings = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(App.Settings))!;
        var root = new DockPanel { Margin = new Thickness(22) }; Content = root;
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) }; DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        var heading = new StackPanel { Margin = new Thickness(2, 0, 0, 18) }; heading.Children.Add(new TextBlock { Text = L.T("Настройте под себя"), FontSize = 24, FontWeight = FontWeights.SemiBold }); heading.Children.Add(DialogUi.Label(L.T("Оформление, сочетания клавиш и локальное хранение снимков."))); DockPanel.SetDock(heading, Dock.Top); root.Children.Add(heading);
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto }; root.Children.Add(scroll); var panel = new StackPanel(); scroll.Content = panel;
        var appearance = DialogUi.Card(panel, L.T("Оформление"));
        appearance.Children.Add(DialogUi.Label(L.T("Синяя, графитовая или светло-серая тема. Выбор применяется ко всем окнам и меню трея.")));
        var theme = new ComboBox { ItemsSource = ThemeService.Choices, DisplayMemberPath = "Name", SelectedValuePath = "Id", SelectedValue = settings.Theme, Margin = new Thickness(0, 8, 0, 0) }; appearance.Children.Add(theme);
        theme.SelectionChanged += (_, _) => { if (theme.SelectedValue is string id) { settings.Theme = id; ThemeService.Apply(id); } };
        Closed += (_, _) => { if (DialogResult != true) ThemeService.Apply(App.Settings.Theme); };
        appearance.Children.Add(DialogUi.Label(L.T("Язык интерфейса")));
        var language = new ComboBox { Name = "LanguageCombo", ItemsSource = L.Choices, DisplayMemberPath = "Name", SelectedValuePath = "Id", SelectedValue = settings.Language };
        appearance.Children.Add(language);
        appearance.Children.Add(DialogUi.Label(L.T("После сохранения перезапустите приложение, чтобы изменить язык интерфейса. Языки OCR выбираются отдельно.")));
        var ocr = DialogUi.Card(panel, L.T("Языки OCR"));
        ocr.Children.Add(DialogUi.Label(L.T("Все модели включены в сборку и работают без интернета. Выберите языки текста на ваших снимках.")));
        var ocrChoices = new Dictionary<string, CheckBox>(); var ocrRow = new WrapPanel();
        foreach (var item in new[] { ("rus", "Русский"), ("eng", "English"), ("spa", "Español"), ("fra", "Français"), ("deu", "Deutsch") })
        {
            var choice = new CheckBox { Name = "OcrLanguage_" + item.Item1, Content = item.Item2, IsChecked = settings.OcrLanguages.Contains(item.Item1), Margin = new Thickness(0, 3, 16, 3) }; ocrChoices[item.Item1] = choice; ocrRow.Children.Add(choice);
        }
        ocr.Children.Add(ocrRow);
        var keyboard = DialogUi.Card(panel, L.T("Горячие клавиши"));
        keyboard.Children.Add(DialogUi.Label(L.T("Нажмите поле и введите сочетание. Backspace / Delete отключает команду. Статус регистрации обновляется при сохранении.")));
        var inputs = new Dictionary<string, TextBox>();
        foreach (var action in HotkeyService.Actions)
        {
            var row = new Grid { Margin = new Thickness(0, 10, 0, 0) }; row.ColumnDefinitions.Add(new ColumnDefinition()); row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) });
            row.Children.Add(new TextBlock { Text = action.Value, VerticalAlignment = VerticalAlignment.Center });
            var input = new TextBox { Text = settings.Hotkeys.GetValueOrDefault(action.Key, ""), IsReadOnly = true, ToolTip = L.T("Нажмите сочетание клавиш") }; Grid.SetColumn(input, 1); row.Children.Add(input); inputs[action.Key] = input;
            input.PreviewKeyDown += (_, args) =>
            {
                Key key = args.Key == Key.System ? args.SystemKey : args.Key;
                if (key == Key.Tab && (Keyboard.Modifiers & ~ModifierKeys.Shift) == 0 || key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None) return;
                args.Handled = true;
                if (key is Key.Back or Key.Delete) { input.Text = ""; return; }
                if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
                var parts = new List<string>(); ModifierKeys modifiers = Keyboard.Modifiers;
                if (modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl"); if (modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt"); if (modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift"); if (modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win"); parts.Add(key.ToString()); input.Text = string.Join('+', parts);
            };
            keyboard.Children.Add(row);
            var status = statuses.FirstOrDefault(s => s.Action == action.Key);
            var label = DialogUi.Label(status?.Message ?? L.T("Не проверено")); label.FontSize = 11; label.Margin = new Thickness(0, 4, 0, 0);
            label.SetResourceReference(TextBlock.ForegroundProperty, status?.Registered == true ? "AccentBrush" : "WarningBrush"); keyboard.Children.Add(label);
        }
        keyboard.Children.Add(DialogUi.Button(L.T("Вернуть стандартные клавиши"), () => { foreach (var pair in new AppSettings().Hotkeys) inputs[pair.Key].Text = pair.Value; }));
        var files = DialogUi.Card(panel, L.T("Сохранение файлов")); files.Children.Add(DialogUi.Label(L.T("Формат по умолчанию")));
        var format = new ComboBox { ItemsSource = new[] { "PNG", "JPEG" }, SelectedItem = settings.DefaultFormat, Width = 180, HorizontalAlignment = HorizontalAlignment.Left }; files.Children.Add(format);
        var qualityLabel = DialogUi.Label(L.T("Качество JPEG · ") + settings.JpegQuality + "%"); files.Children.Add(qualityLabel);
        var quality = new Slider { Minimum = 1, Maximum = 100, Value = settings.JpegQuality, TickFrequency = 1, IsSnapToTickEnabled = true }; quality.ValueChanged += (_, _) => qualityLabel.Text = L.T("Качество JPEG · ") + (int)quality.Value + "%"; files.Children.Add(quality);
        var archive = DialogUi.Card(panel, L.T("История снимков"));
        var history = new CheckBox { Content = L.T("Сохранять отдельную историю снимков"), IsChecked = settings.KeepHistory }; archive.Children.Add(history);
        archive.Children.Add(DialogUi.Label(L.T("Лимит истории, 1–1000 снимков. Открытые вкладки этим лимитом не ограничены.")));
        var limit = new TextBox { Text = settings.HistoryLimit.ToString(), Width = 120, HorizontalAlignment = HorizontalAlignment.Left }; archive.Children.Add(limit);
        var general = DialogUi.Card(panel, L.T("Работа приложения"));
        var tray = new CheckBox { Content = L.T("При закрытии окна продолжать работу в трее"), IsChecked = settings.CloseToTray }; general.Children.Add(tray);
        var startup = new CheckBox { Content = L.T("Запускать вместе с Windows, сразу в трее"), IsChecked = settings.StartWithWindows }; general.Children.Add(startup);
        general.Children.Add(DialogUi.Label(AutostartService.Status(settings.StartWithWindows, App.Store.Root)));
        general.Children.Add(DialogUi.Label(L.T("Вкладки с разметкой сохраняются автоматически. Закрытые вкладки можно вернуть в текущем запуске: Ctrl+Shift+T.")));
        var temporary = DialogUi.Card(panel, L.T("Временные файлы"));
        var cacheSize = DialogUi.Label(L.F("Кэш: {0:0.0} МБ. Вкладки и история хранятся отдельно.", App.Store.CacheBytes / 1048576.0)); temporary.Children.Add(cacheSize);
        var cacheActions = new StackPanel { Orientation = Orientation.Horizontal };
        cacheActions.Children.Add(DialogUi.Button(L.T("Открыть кэш"), () => Native.OpenDirectory(App.Store.CacheDirectory)));
        cacheActions.Children.Add(DialogUi.Button(L.T("Очистить кэш"), () => { App.Store.ClearCache(); cacheSize.Text = L.F("Кэш: {0:0.0} МБ. Вкладки и история сохранены.", App.Store.CacheBytes / 1048576.0); })); temporary.Children.Add(cacheActions);
        temporary.Children.Add(DialogUi.Label(L.T("Папка данных: ") + App.Store.Root));
        temporary.Children.Add(DialogUi.Button(L.T("Открыть папку данных"), () => Native.OpenDirectory(App.Store.Root)));
        var error = DialogUi.Label(""); error.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush"); error.Visibility = Visibility.Collapsed; DockPanel.SetDock(error, Dock.Bottom); root.Children.Insert(1, error);
        var cancel = DialogUi.Button(L.T("Отмена"), () => DialogResult = false);
        cancel.IsCancel = true;
        footer.Children.Add(cancel);
        footer.Children.Add(DialogUi.Button(L.T("Сохранить"), () =>
        {
            try
            {
                var selectedOcr = ocrChoices.Where(pair => pair.Value.IsChecked == true).Select(pair => pair.Key).ToList();
                if (selectedOcr.Count == 0) throw new InvalidOperationException(L.T("Выберите хотя бы один язык OCR."));
                settings.OcrLanguages = selectedOcr;
                foreach (var input in inputs) { if (input.Value.Text.Length > 0 && !HotkeyService.TryParse(input.Value.Text, out _, out _)) throw new InvalidOperationException(L.T("Недопустимое сочетание: ") + input.Value.Text); settings.Hotkeys[input.Key] = input.Value.Text; }
                var gestures = settings.Hotkeys.Values.Where(s => s.Length > 0).ToArray();
                if (gestures.Distinct(StringComparer.OrdinalIgnoreCase).Count() != gestures.Length) throw new InvalidOperationException(L.T("Разным командам назначено одинаковое сочетание."));
                if (!int.TryParse(limit.Text, out int max) || max < 1 || max > 1000) throw new InvalidOperationException(L.T("Количество снимков: от 1 до 1000."));
                settings.HistoryLimit = max; settings.DefaultFormat = format.SelectedItem.ToString()!; settings.JpegQuality = (int)quality.Value; settings.CloseToTray = tray.IsChecked == true; settings.KeepHistory = history.IsChecked == true; settings.StartWithWindows = startup.IsChecked == true;
                if (settings.StartWithWindows || settings.StartWithWindows != App.Settings.StartWithWindows) AutostartService.Set(settings.StartWithWindows, App.Store.Root);
                settings.Language = L.NormalizeId(language.SelectedValue as string);
                App.Store.SaveSettings(settings); App.Settings = settings; ThemeService.Apply(settings.Theme); DialogResult = true;
            }
            catch (Exception ex) { error.Text = ex.Message; error.Visibility = Visibility.Visible; }
        }, true));
    }
}
