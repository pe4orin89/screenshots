using System.Windows;
using System.Windows.Controls;

namespace Screenshots.Controls;

public sealed class ToolTipTemplateSelector : DataTemplateSelector
{
    public override DataTemplate? SelectTemplate(object item, DependencyObject container) => item is string && container is FrameworkElement element ? element.TryFindResource("WrappedToolTipText") as DataTemplate : null;
}
