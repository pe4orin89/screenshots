using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Screenshots.Models;

namespace Screenshots.Services;

internal static class TextStyleService
{
    internal static event Action? Changed;
    internal static SavedTextStyle? Remembered => App.Settings.TextStyles.FirstOrDefault(s => s.Id == App.Settings.LastSelectedStyleId);
    internal static string NormalizeName(string? name) => Regex.Replace((name ?? "").Normalize(NormalizationForm.FormC).Trim(), @"\s+", " ");
    internal static string? ValidateName(string? name, Guid? except = null)
    {
        string normalized = NormalizeName(name);
        if (normalized.Length == 0) return L.T("Введите название стиля.");
        return App.Settings.TextStyles.Any(s => s.Id != except && StringComparer.OrdinalIgnoreCase.Equals(NormalizeName(s.Name), normalized))
            ? L.T("Стиль с таким названием уже существует. Выберите другое название.") : null;
    }
    internal static string SuggestName(string name, IEnumerable<SavedTextStyle>? styles = null)
    {
        string basis = NormalizeName(name); if (basis.Length == 0) basis = L.T("Мой стиль");
        var names = (styles ?? App.Settings.TextStyles).Select(s => NormalizeName(s.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Unique(basis, names);
    }
    private static string Unique(string basis, HashSet<string> names)
    {
        string name = basis; for (int suffix = 2; names.Contains(name); suffix++) name = basis + " (" + suffix + ")"; return name;
    }
    internal static void NormalizeExisting(AppSettings settings)
    {
        var source = (settings.TextStyles ?? new()).Where(s => s != null).ToList();
        var reserved = source.Select(s => NormalizeName(s.Name)).Where(n => n.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var ids = new HashSet<Guid>();
        foreach (var style in source)
        {
            string name = NormalizeName(style.Name); if (name.Length == 0) name = L.T("Мой стиль");
            if (used.Contains(name)) name = Unique(name, reserved);
            style.Name = name; used.Add(name); reserved.Add(name);
            style.ToolThickness = ToolStyleDefaults.Complete(style.ToolThickness);
            if (style.Id == Guid.Empty || !ids.Add(style.Id)) { do { style.Id = Guid.NewGuid(); } while (!ids.Add(style.Id)); }
        }
        settings.TextStyles = source;
        if (!source.Any(s => s.Id == settings.LastSelectedStyleId)) settings.LastSelectedStyleId = null;
    }
    internal static SavedTextStyle Draft(string name, Annotation a, IReadOnlyDictionary<EditorTool, double>? widths = null) => Capture(name, Guid.NewGuid(), a, widths);
    private static SavedTextStyle Capture(string name, Guid id, Annotation a, IReadOnlyDictionary<EditorTool, double>? widths = null) => new()
    {
        Id = id, Name = NormalizeName(name), FontFamily = a.FontFamily, FontSize = a.FontSize, Color = a.Color, Fill = a.Fill, ConnectorColor = a.ConnectorColor,
        Bold = a.Bold, FontWeightOverride = a.FontWeightOverride, Italic = a.Italic, Outline = a.TextOutline, OutlineColor = a.TextOutlineColor, OutlineWidth = a.TextOutlineWidth, TextBlurRadius = a.TextBlurRadius, Shadow = a.Shadow, ToolThickness = ToolStyleDefaults.Complete(widths)
    };
    internal static DrawingDefaults SettingsFor(SavedTextStyle style)
    {
        if (style.ToolSettings != null) return style.ToolSettings.Clone();
        var appearance = new Annotation(); ApplyLegacy(style, appearance);
        return DrawingDefaults.Create(appearance, ToolStyleDefaults.Complete(style.ToolThickness));
    }
    internal static void Apply(SavedTextStyle style, Annotation a)
    {
        if (style.ToolSettings != null)
        { SettingsFor(style).For(a.Tool).Apply(a, true); return; }
        ApplyLegacy(style, a);
    }
    private static void ApplyLegacy(SavedTextStyle style, Annotation a)
    {
        a.FontFamily = style.FontFamily; a.FontSize = style.FontSize; a.Color = a.Tool == EditorTool.ProcessConnector ? style.ConnectorColor ?? style.Color : style.Color; a.Fill = style.Fill; a.ConnectorColor = style.ConnectorColor;
        a.Bold = style.Bold; a.FontWeightOverride = style.FontWeightOverride; a.Italic = style.Italic; a.TextOutline = style.Outline; a.TextOutlineColor = style.OutlineColor; a.TextOutlineWidth = style.OutlineWidth; a.TextBlurRadius = style.TextBlurRadius;
        a.Shadow = style.Shadow;
        if (Array.IndexOf(ToolStyleDefaults.StrokeTools, a.Tool) >= 0) a.Thickness = ToolStyleDefaults.Complete(style.ToolThickness)[a.Tool] / AnnotationTransforms.Scale(a);
        if (a.Tool == EditorTool.Step) { a.Fill = style.Color; a.Color = "#FFFFFFFF"; a.StepColorsSeparated = true; }
    }
    internal static SavedTextStyle Create(string name, Annotation appearance, IReadOnlyDictionary<EditorTool, double>? widths = null)
    {
        string? error = ValidateName(name); if (error != null) throw new ArgumentException(error);
        return SaveEdited(null, Draft(name, appearance, widths));
    }
    internal static SavedTextStyle Update(Guid id, Annotation appearance, IReadOnlyDictionary<EditorTool, double>? widths = null, bool remember = false)
    {
        var current = App.Settings.TextStyles.SingleOrDefault(s => s.Id == id) ?? throw new InvalidOperationException(L.T("Выберите сохранённый стиль для обновления."));
        return SaveEdited(id, Capture(current.Name, current.Id, appearance, widths ?? current.ToolThickness), remember);
    }
    internal static SavedTextStyle Copy(SavedTextStyle source)
    {
        var appearance = new Annotation(); ApplyLegacy(source, appearance); var copy = Capture(source.Name, source.Id, appearance, source.ToolThickness); copy.ToolSettings = source.ToolSettings?.Clone(); return copy;
    }
    internal static SavedTextStyle SaveEdited(Guid? id, SavedTextStyle draft, bool remember = false)
    {
        string? error = ValidateName(draft.Name, id); if (error != null) throw new ArgumentException(error);
        if (id.HasValue && !App.Settings.TextStyles.Any(s => s.Id == id.Value)) throw new InvalidOperationException(L.T("Выберите сохранённый стиль для обновления."));
        var saved = Copy(draft); saved.Id = id ?? Guid.NewGuid(); saved.Name = NormalizeName(saved.Name);
        Commit(id.HasValue ? App.Settings.TextStyles.Select(s => s.Id == id ? saved : s).ToList() : App.Settings.TextStyles.Append(saved).ToList(), remember ? saved.Id : App.Settings.LastSelectedStyleId); return saved;
    }
    internal static void RememberSelection(Guid id)
    {
        if (!App.Settings.TextStyles.Any(s => s.Id == id)) throw new InvalidOperationException(L.T("Стиль уже удалён."));
        if (App.Settings.LastSelectedStyleId != id) Commit(App.Settings.TextStyles, id, false);
    }
    internal static SavedTextStyle Delete(Guid id)
    {
        var removed = App.Settings.TextStyles.SingleOrDefault(s => s.Id == id) ?? throw new InvalidOperationException(L.T("Стиль уже удалён."));
        Commit(App.Settings.TextStyles.Where(s => s.Id != id).ToList(), App.Settings.LastSelectedStyleId == id ? null : App.Settings.LastSelectedStyleId); return removed;
    }
    internal static EditorSessionState WithDrawingDefaults(EditorSessionState session, SavedTextStyle style)
    {
        var appearance = session.Style.Clone(); Apply(style, appearance); var widths = ToolStyleDefaults.Complete(style.ToolThickness);
        appearance.Thickness = widths.TryGetValue(session.Tool, out double width) ? width : ToolStyleDefaults.Thickness(session.Tool);
        return new EditorSessionState { Document = session.Document, Undo = session.Undo, Redo = session.Redo, SelectedId = session.SelectedId, SelectedIds = session.SelectedIds, SelectionFrame = session.SelectionFrame, Tool = session.Tool, Style = appearance, ToolThickness = widths, ToolSettings = SettingsFor(style) };
    }
    private static void Commit(List<SavedTextStyle> styles, Guid? selected, bool notify = true)
    {
        var previous = App.Settings.TextStyles; var previousId = App.Settings.LastSelectedStyleId; App.Settings.TextStyles = styles;
        App.Settings.LastSelectedStyleId = styles.Any(s => s.Id == selected) ? selected : null;
        try { App.Store.SaveSettings(App.Settings); }
        catch { App.Settings.TextStyles = previous; App.Settings.LastSelectedStyleId = previousId; throw; }
        if (notify) Changed?.Invoke();
    }
}
