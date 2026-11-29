using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;

namespace Screenshots.Mac;

public sealed partial class MainWindow
{
    private TrayIcon? tray;
    private bool exiting;
    private void InitializeTray(bool check = false)
    {
        if (StartupCheck.Active && !check || tray != null) return;
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("AppIcon.png")!;
        var menu = new NativeMenu();
        void Add(string title, Action action)
        {
            var item = new NativeMenuItem(Words.T(title)); item.Click += (_, _) => action(); menu.Add(item);
        }
        Add("Show editor", RestoreEditor);
        menu.Add(new NativeMenuItemSeparator());
        Add("Region", () => Run(() => Capture("region", true)));
        Add("Window", () => Run(() => Capture("window", true)));
        Add("Main display", () => Run(() => Capture("monitor", true)));
        menu.Add(new NativeMenuItemSeparator());
        Add("Quit", Quit);
        tray = new TrayIcon { Icon = new WindowIcon(stream), ToolTipText = "Screenshots", Menu = menu, IsVisible = true };
        tray.Clicked += (_, _) => RestoreEditor();
        TrayIcon.SetIcons(Application.Current!, new TrayIcons { tray });
        if (Application.Current!.TryGetFeature(typeof(IActivatableLifetime)) is IActivatableLifetime activatable)
            activatable.Activated += (_, e) => { if (!exiting && e.Kind == ActivationKind.Reopen) RestoreEditor(); };
    }
    private void RestoreEditor() { Show(); if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal; Activate(); }
    private void HideEditor() { scene.FinishText(true); SaveSession(); Hide(); }
    internal void PrepareToQuit()
    {
        exiting = true; scene.FinishText(true); saveTimer.Stop(); SaveSession();
        tray?.Dispose(); tray = null;
        if (!StartupCheck.Active) Native.ss_hotkeys_stop();
    }
    private void Quit()
    {
        PrepareToQuit();
        (Application.Current!.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();
    }
}
