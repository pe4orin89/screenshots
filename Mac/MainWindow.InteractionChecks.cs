using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using Screenshots.Mac.Core;

namespace Screenshots.Mac;

public sealed partial class MainWindow
{
    private bool checkingLifetime;
    internal async Task CheckInteractions(string report)
    {
        if (!StartupCheck.Active) throw new InvalidOperationException("Interaction checks require the isolated startup-test profile.");
        void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); Console.WriteLine("PASS " + message); }
        void Capture(Control control, string suffix)
        {
            control.UpdateLayout(); var bounds = control.Bounds;
            using var bitmap = new RenderTargetBitmap(new PixelSize(Math.Max(1,(int)Math.Ceiling(bounds.Width)), Math.Max(1,(int)Math.Ceiling(bounds.Height))), new Vector(96,96));
            bitmap.Render(control); bitmap.Save(report + "-" + suffix + ".png");
        }
        var text = new Mark { Tool = Tool.Text, X = 80, Y = 90, Text = "", FontSize = 28, Color = "#FF315B8A" };
        Active.Objects.Add(text); Active.SelectedId = text.Id; scene.BeginText(text, true);
        await Task.Delay(120); UpdateLayout();
        scene.InlineEditor!.Text = "First line"; UpdateLayout(); double y = scene.InlineBounds.Y;
        scene.InlineEditor.Text = "First line\n"; UpdateLayout();
        Require(Math.Abs(scene.InlineBounds.Y - y) < .1, "Enter keeps inline text anchored before the next character");
        scene.InlineEditor.Text = "First line\nSecond line"; UpdateLayout(); Capture(this, "inline"); scene.FinishText(true);
        scene.BeginText(text, false); await Task.Delay(120); UpdateLayout();
        Require(scene.InlineEditor!.Text == "First line\nSecond line" && scene.InlineEditor.SelectionStart == scene.InlineEditor.SelectionEnd, "Reopening text preserves content without selecting it all");
        scene.InlineEditor.Text = "Cancel this"; scene.FinishText(false);
        Require(text.Text == "First line\nSecond line", "Escape restores existing inline text");
        var style = preferences.CaptureStyle("CI preset", text); style.Tools[Tool.Arrow].Thickness = 15;
        var saved = preferences.SaveStyle(null, style); ApplyStyle(saved, false);
        var loaded = Preferences.Load(PlatformServices.SettingsPath);
        Require(loaded.Styles.Any(s => s.Id == saved.Id) && loaded.For(Tool.Arrow).Thickness == 15, "Saved style restores independent tool settings");
        var layers = ShowLayers(layersAction); await Task.Delay(200);
        Capture((Control)layers.Content!, "layers"); layers.Hide();
        var card = BuildStyleWindow(saved, false); card.Show(this); await Task.Delay(200); card.UpdateLayout();
        Require(card.ClientSize.Height <= card.MaxHeight + 1 && card.ClientSize.Height > 200, "Style card fits the available screen height");
        Capture(card, "style-card"); card.Close();
        var small = Dialogs.Window(this, "Canvas", 360, 600); small.Content = new TextBlock { Text = "Small content", Margin = new Thickness(20) }; small.Show(this); await Task.Delay(150); small.UpdateLayout();
        Require(small.ClientSize.Height < 180, "Small dialogs size to their content"); small.Close();
        InitializeTray(true);
        Require(tray != null && tray.IsVisible && tray.Menu!.Items.Count >= 5, "Native menu-bar icon and actions are available");
        WindowState = WindowState.Minimized; await Task.Delay(150);
        Require(!exiting && tray!.IsVisible && (Application.Current!.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)!.Windows.Contains(this), "Minimising keeps the application and menu-bar icon running");
        RestoreEditor(); await Task.Delay(120);
        int count = documents.Count;
        checkingLifetime = true; Close(); await Task.Delay(120);
        Require(!IsVisible && !exiting && (Application.Current!.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)!.ShutdownMode == ShutdownMode.OnExplicitShutdown, "Closing hides the editor without terminating the app");
        RestoreEditor(); await Task.Delay(120); checkingLifetime = false;
        Require(IsVisible && documents.Count == count, "Restoring the window keeps the open tabs without duplicating them");
        tray?.Dispose(); tray = null;
        preferences.DeleteStyle(saved.Id); preferences.Save(PlatformServices.SettingsPath); StyleCaption();
        Console.WriteLine("PASS macOS styles / inline text / layers / dialog sizing / resident lifetime interactions");
    }
}
