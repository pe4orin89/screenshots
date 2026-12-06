using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;

namespace Screenshots.Mac;

public sealed partial class MainWindow
{
    private TrayIcon? tray;
    private NativeMenuItem[] trayCaptureItems = [];
    private bool exiting;
    private void InitializeTray(bool check = false)
    {
        if (StartupCheck.Active && !check || tray != null) return;
        tray = new TrayIcon { IsVisible = false, Icon = EditorIcon.StatusIcon(), ToolTipText = "Screenshots", Menu = BuildTrayMenu() };
        MacOSProperties.SetIsTemplateIcon(tray, true);
        tray.IsVisible = true;
        tray.Clicked += (_, _) => RestoreEditor();
        TrayIcon.SetIcons(Application.Current!, new TrayIcons { tray });
        if (Application.Current!.TryGetFeature(typeof(IActivatableLifetime)) is IActivatableLifetime activatable)
            activatable.Activated += (_, e) => { if (!exiting && e.Kind == ActivationKind.Reopen) RestoreEditor(); };
    }

    private NativeMenu BuildTrayMenu()
    {
        var menu = new NativeMenu();
        NativeMenuItem Add(string title, Action action, string icon)
        {
            var item = new NativeMenuItem(title) { Icon = EditorIcon.NativeMenuIcon(icon) };
            item.Click += (_, _) => action();
            menu.Add(item);
            return item;
        }
        Add(Words.T("Show editor"), RestoreEditor, "window");
        menu.Add(new NativeMenuItemSeparator());
        trayCaptureItems = new NativeMenuItem[CaptureShortcuts.Length];
        for (int i = 0; i < trayCaptureItems.Length; i++)
        {
            int index = i;
            trayCaptureItems[index] = Add(Words.T(CaptureShortcuts[index].Label), () => CaptureInActiveEditor(CaptureShortcuts[index].Mode), CaptureModeIcon(CaptureShortcuts[index].Mode));
        }
        Add(Words.T("Main display"), () => CaptureInActiveEditor("main"), "monitor");
        Add(Words.T("All displays"), () => CaptureInActiveEditor("all"), "monitor");
        RefreshTrayMenu();
        menu.Add(new NativeMenuItemSeparator());
        Add(Words.T("Quit"), Quit, "power");
        return menu;
    }

    private void RefreshTrayMenu()
    {
        // The macOS exporter keeps the original NativeMenu for the tray icon.
        for (int index = 0; index < trayCaptureItems.Length; index++)
        {
            var shortcut = CaptureShortcuts[index];
            string caption = Words.T(shortcut.Label);
            if (IsGlobalShortcut(index)) caption += "    " + captureHotkeys[index].Text;
            trayCaptureItems[index].Header = caption;
            trayCaptureItems[index].IsEnabled = shortcut.Mode != "last" || preferences.LastRegion != null;
        }
    }
    private void RestoreEditor() { Show(); if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal; Activate(); }
    private void HideEditor() { scene.FinishText(true); SaveSession(); Hide(); }
    internal void PrepareToQuit()
    {
        if (!IsMainEditor) { mainEditor.PrepareToQuit(); return; }
        if (exiting) return;
        exiting = true;
        foreach (var editor in Editors)
        {
            editor.scene.FinishText(true);
            editor.saveTimer.Stop();
        }
        SaveSession();
        tray?.Dispose(); tray = null; trayCaptureItems = [];
        if (!StartupCheck.Active) Native.ss_hotkeys_stop();
    }
    private void Quit()
    {
        PrepareToQuit();
        (Application.Current!.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();
    }
}
