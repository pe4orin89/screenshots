using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Screenshots.Controls;

public static class EditorChrome
{
    public static readonly DependencyProperty RadiusProperty = DependencyProperty.RegisterAttached(
        "Radius", typeof(CornerRadius), typeof(EditorChrome), new FrameworkPropertyMetadata(new CornerRadius(10)));

    public static CornerRadius GetRadius(DependencyObject control) => (CornerRadius)control.GetValue(RadiusProperty);
    public static void SetRadius(DependencyObject control, CornerRadius value) => control.SetValue(RadiusProperty, value);

    public static readonly DependencyProperty HoverProperty = DependencyProperty.RegisterAttached(
        "Hover", typeof(Brush), typeof(EditorChrome));

    public static Brush? GetHover(DependencyObject control) => (Brush?)control.GetValue(HoverProperty);
    public static void SetHover(DependencyObject control, Brush? value) => control.SetValue(HoverProperty, value);

    // Animate only the extra paint layer, so document swatches and focus outlines stay exact.
    public static readonly DependencyProperty HighlightedProperty = DependencyProperty.RegisterAttached(
        "Highlighted", typeof(bool), typeof(EditorChrome), new PropertyMetadata(false,
            (sender, e) => Fade((UIElement)sender, (bool)e.NewValue ? 1 : 0)));

    public static bool GetHighlighted(DependencyObject control) => (bool)control.GetValue(HighlightedProperty);
    public static void SetHighlighted(DependencyObject control, bool value) => control.SetValue(HighlightedProperty, value);

    private static void Fade(UIElement element, double target)
    {
        if (!SystemParameters.ClientAreaAnimation || SystemParameters.HighContrast)
        {
            element.BeginAnimation(UIElement.OpacityProperty, null);
            element.SetValue(UIElement.OpacityProperty, target);
            return;
        }
        element.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(element.Opacity, target, TimeSpan.FromMilliseconds(130))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.HoldEnd
            });
    }
}
