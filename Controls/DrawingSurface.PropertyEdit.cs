using Screenshots.Models;

namespace Screenshots.Controls;

public sealed partial class DrawingSurface
{
    private DocumentSnapshot? _propertyBefore;
    private bool _propertyChanged;
    internal void BeginPropertyEdit()
    {
        EndPropertyEdit(); FinishInlineText(true);
        if (Image != null) _propertyBefore = Snapshot();
        _propertyChanged = false;
    }
    internal void EndPropertyEdit()
    {
        var before = _propertyBefore; bool changed = _propertyChanged;
        _propertyBefore = null; _propertyChanged = false;
        if (before != null && changed) { Remember(before); Changed(); }
    }
}
