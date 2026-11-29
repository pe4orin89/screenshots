using System;
using System.Windows;
using System.Windows.Interop;

namespace Screenshots.Services;

public static class AppTheme
{
    public static void Apply(Window window)
    {
        // Implicit Window styles do not match derived classes such as SettingsWindow.
        window.Style = (Style)Application.Current.FindResource(typeof(Window));
        window.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "BackgroundBrush");
        window.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "TextBrush");
        window.Icon = AppIcon.WindowImage;
        window.SourceInitialized += (_, _) => Native.StyleTitleBar(new WindowInteropHelper(window).Handle);
    }
}
