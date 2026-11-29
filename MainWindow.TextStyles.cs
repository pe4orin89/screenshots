using System;
using System.Linq;
using System.Windows;
using Screenshots.Models;
using Screenshots.Services;
using Screenshots.Views;

namespace Screenshots;

public partial class MainWindow
{
    private bool _syncTextStyles;
    private void InitializeTextStyles() { StylesInput.ItemsSource = App.Settings.TextStyles; TextStyleService.Changed += RefreshTextStyles; RestoreRememberedStyleDefaults(); RefreshTextStyleActions(); }
    private void RestoreRememberedStyleDefaults()
    {
        if (_latestDrawingDefaults is { } current) Surface.ImportDrawingDefaults(current);
        else if (App.Settings.DrawingDefaults is { } defaults) Surface.ImportDrawingDefaults(defaults);
        else if (TextStyleService.Remembered is { } style) Surface.ApplyStyleDefaults(style);
        RefreshTextStyles(App.Settings.LastSelectedStyleId);
    }
    private void UseSavedStyleDefaults(SavedTextStyle style)
    {
        Surface.ApplyStyleDefaults(style); RefreshTextStyles(style.Id); SyncProperties();
    }
    private void RefreshTextStyleActions()
    {
        ApplyTextStyleButton.IsEnabled = StylesInput.SelectedItem is SavedTextStyle && Surface.SelectionCount > 0;
        RememberToolStyleButton.IsEnabled = Surface.SelectionCount == 1;
        UpdateTextStyleButton.IsEnabled = StylesInput.SelectedItem is SavedTextStyle;
        EditTextStyleButton.IsEnabled = StylesInput.SelectedItem is SavedTextStyle;
        UpdateTextStyleButton.ToolTip = StylesInput.SelectedItem is SavedTextStyle current ? L.F("Перезаписать параметры стиля «{0}»", current.Name) : L.T("Выберите сохранённый стиль для обновления.");
    }
    private void ApplyTextStyleClick(object sender, RoutedEventArgs e)
    {
        if (StylesInput.SelectedItem is SavedTextStyle style) ApplyChosenStyle(style);
    }
    private void ApplyChosenStyle(SavedTextStyle style)
    {
        var previous = App.Settings.LastSelectedStyleId;
        try { TextStyleService.RememberSelection(style.Id); Surface.EndPropertyEdit(); Surface.FinishInlineText(true); Surface.ApplySavedStyle(style); SyncProperties(); }
        catch (Exception ex) { RefreshTextStyles(previous); ReportError(ex); }
    }
    private void RefreshTextStyles() => RefreshTextStyles((StylesInput.SelectedItem as SavedTextStyle)?.Id);
    private void RefreshTextStyles(Guid? selected)
    {
        _syncTextStyles = true;
        try
        {
            StylesInput.ItemsSource = null; StylesInput.ItemsSource = App.Settings.TextStyles;
            StylesInput.SelectedItem = selected.HasValue ? App.Settings.TextStyles.FirstOrDefault(s => s.Id == selected) : null;
            RefreshTextStyleActions();
        }
        finally { _syncTextStyles = false; }
    }
    private void UpdateTextStyleClick(object sender, RoutedEventArgs e)
    {
        try
        {
            if (StylesInput.SelectedItem is not SavedTextStyle selected) return;
            Surface.EndPropertyEdit(); Surface.FinishInlineText(true);
            var draft = Surface.CaptureStyleSet(selected.Name);
            var style = TextStyleService.SaveEdited(selected.Id, draft, true);
            UseSavedStyleDefaults(style); SetStatus(L.F("Стиль «{0}» обновлён", style.Name));
        }
        catch (Exception ex) { ReportError(ex); }
    }
    private void EditTextStyleClick(object sender, RoutedEventArgs e)
    {
        if (StylesInput.SelectedItem is not SavedTextStyle selected) return;
        Surface.EndPropertyEdit(); Surface.FinishInlineText(true); CloseOptions();
        var dialog = new StyleEditorDialog(selected, false) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        if (dialog.DeletedStyle is { } deleted) SetStatus(L.F("Стиль «{0}» удалён", deleted.Name));
        else if (dialog.SavedStyle is { } style) { UseSavedStyleDefaults(style); SetStatus(L.F("Стиль «{0}» обновлён", style.Name)); }
    }
}
