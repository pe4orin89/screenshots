using Screenshots.Models;

namespace Screenshots.Controls;

public sealed partial class DrawingSurface
{
    private DocumentSnapshot? _propertyBefore;
    private bool _propertyChanged;
    private DrawingDefaults? _propertyDefaultsBefore;
    private bool _propertyDefaultsChanged;

    internal void BeginPropertyEdit(bool previewDefaults = false)
    {
        EndPropertyEdit(); FinishInlineText(true);
        if (Image != null) _propertyBefore = Snapshot();
        if (previewDefaults) _propertyDefaultsBefore = ExportDrawingDefaults();
    }

    internal void EndPropertyEdit(bool commit = true)
    {
        var before = _propertyBefore;
        var defaults = _propertyDefaultsBefore;
        bool changed = _propertyChanged, defaultsChanged = _propertyDefaultsChanged;
        _propertyBefore = null; _propertyChanged = false;
        _propertyDefaultsBefore = null; _propertyDefaultsChanged = false;
        if (before != null && changed)
        {
            if (commit) { Remember(before); Changed(); }
            else Restore(before, false);
        }
        if (defaults != null && defaultsChanged)
        {
            if (!commit) { _drawingDefaults = defaults; LoadCurrentDefaults(); SelectionChanged?.Invoke(); }
            else DrawingDefaultsChanged?.Invoke();
        }
    }
}
