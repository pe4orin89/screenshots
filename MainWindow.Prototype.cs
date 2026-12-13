using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Screenshots.Models;
using Screenshots.Views;

namespace Screenshots;

public partial class MainWindow
{
    private bool? _prototypeSelection;
    private void InitializePrototype()
    {
        Surface.RegionSelected += area =>
        {
            if (_prototypeSelection is not bool replace) return;
            _prototypeSelection = null; Guid? document = _workspace.Active?.Id;
            Dispatcher.InvokeAsync(() => { if (_workspace.Active?.Id == document) ShowPrototype(area, replace); });
        };
        var menu = new ContextMenu();
        var erase = new MenuItem { Header = L.T("Очистить до фона") }; erase.Click += (_, _) => BeginPrototype(false); menu.Items.Add(erase);
        var replace = new MenuItem { Header = L.T("Заменить текст") }; replace.Click += (_, _) => BeginPrototype(true); menu.Items.Add(replace); Surface.ContextMenu = menu;
    }
    private void EraseBackgroundClick(object sender, RoutedEventArgs e) => BeginPrototype(false);
    private void ReplaceTextClick(object sender, RoutedEventArgs e) => BeginPrototype(true);
    private void EditTextReplacementClick(object sender, RoutedEventArgs e) => ShowPrototype(null, true);
    private void BeginPrototype(bool replace)
    {
        Surface.EndPropertyEdit(); Surface.FinishInlineText(true); if (Surface.Image == null) { SetStatus(L.T("Сначала откройте снимок.")); return; }
        if (replace && Surface.SelectedTextReplacement() != null) { ShowPrototype(null, true); return; }
        if (Surface.SelectionCount == 1 && Surface.Selected?.Tool is EditorTool.Text or EditorTool.ProcessBlock)
        {
            if (replace) Surface.BeginInlineText(); else if (Surface.Selected.Tool == EditorTool.Text) Surface.DeleteSelected(); else Surface.UpdateSelected(a => a.Text = ""); return;
        }
        if (!Surface.RegionSelection.IsEmpty) { ShowPrototype(Surface.RegionSelection, replace); return; }
        SetTool(EditorTool.RegionSelect); _prototypeSelection = replace;
        SetStatus(replace ? L.T("Обведите надпись для замены. Esc — отмена.") : L.T("Обведите участок для восстановления фона. Esc — отмена."));
    }
    private void ShowPrototype(Rect? area, bool replace)
    {
        try
        {
            CloseOptions();
            Guid? document = _workspace.Active?.Id;
            var replacement = area == null ? Surface.SelectedTextReplacement() : null;
            if (area == null && replacement == null) return;
            var dialog = replacement is { } existing
                ? new PrototypeDialog(Surface.OpenTextReplacement(existing.Patch, existing.Text), Surface.Zoom)
                : new PrototypeDialog(Surface.PrototypeInput(area!.Value), replace, Surface.Zoom);
            dialog.Owner = this;
            if (dialog.ShowDialog() == true && dialog.Result != null)
            {
                if (_workspace.Active?.Id != document)
                {
                    if (!document.HasValue || _workspace.Tabs.All(t => t.Id != document)) { SetStatus(L.T("Исходная вкладка больше не открыта в этом окне.")); return; }
                    ActivateTab(document.Value);
                }
                if (replacement is { } old)
                {
                    if (!Surface.UpdateTextReplacement(old.Patch.Id, old.Text.Id, dialog.Result)) return;
                }
                else Surface.ApplyPrototypeChange(dialog.Result);
                Surface.Select(null);
                SetTool(EditorTool.Select);
                SetStatus(L.T("Изменение применено отдельными объектами · Ctrl+Z — отмена"));
            }
        }
        catch (Exception ex) { ReportError(ex); }
    }
}
