using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace Screenshots.Mac;

// Exercise the normal Avalonia/AppKit startup through Launch Services. Keep CI
// preferences and restored tabs separate, and never register global shortcuts.
internal static class StartupCheck
{
    private static string? report;
    private static readonly CancellationTokenSource deadline = new();
    internal static bool Active => report != null;
    internal static string? Profile { get; private set; }

    internal static void Configure(string[] args)
    {
        int index = Array.IndexOf(args, "--startup-test");
        if (index < 0) return;
        if (index + 1 >= args.Length) throw new ArgumentException("--startup-test requires an absolute report path.");
        if (!Path.IsPathFullyQualified(args[index + 1])) throw new ArgumentException("The startup report path must be absolute.");
        report = Path.GetFullPath(args[index + 1]);
        Profile = report + ".profile";
        Directory.CreateDirectory(Profile);
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(60), deadline.Token);
                Failed(new TimeoutException("GUI startup and interaction checks did not finish within 60 seconds."));
                Environment.Exit(2);
            }
            catch (OperationCanceledException) { }
        });
    }

    internal static void Observe(Window window, IClassicDesktopStyleApplicationLifetime desktop)
    {
        window.Opened += Opened;
        void Opened(object? sender, EventArgs args)
        {
            window.Opened -= Opened;
            DispatcherTimer.RunOnce(Check, TimeSpan.FromSeconds(1));
        }

        async void Check()
        {
            try
            {
                if (!window.IsVisible || window.ClientSize.Width < 800 || window.ClientSize.Height < 500 || window.Content == null)
                    throw new InvalidOperationException("The main editor window is not ready.");
                using (var empty = new RenderTargetBitmap(new PixelSize((int)window.ClientSize.Width, (int)window.ClientSize.Height), new Vector(96, 96)))
                {
                    empty.Render(window); empty.Save(report + "-empty.png");
                }
                if (window is MainWindow emptyEditor) await emptyEditor.CheckStitchFromEmptyWorkspace();
                var images = new Dictionary<string, string>();
                foreach (var (theme, width, name) in new[] { ("Blue", 1320d, "blue"), ("Graphite", 1320d, "graphite"), ("Light", 1320d, "light"), ("Blue", 1000d, "compact") })
                {
                    if (window is MainWindow editor) editor.PrepareVisualCheck(theme, width);
                    await Task.Delay(350);
                    window.UpdateLayout();
                    var size = new PixelSize((int)Math.Ceiling(window.ClientSize.Width), (int)Math.Ceiling(window.ClientSize.Height));
                    using var bitmap = new RenderTargetBitmap(size, new Vector(96, 96));
                    bitmap.Render(window);
                    string path = name == "blue" ? report + ".png" : report + "-" + name + ".png";
                    bitmap.Save(path); images[name] = path;
                }
                if (window is MainWindow editorChecks)
                {
                    await editorChecks.CheckCompactToolbar(report!);
                    await editorChecks.CheckInteractions(report!);
                    await editorChecks.CheckDialogLayouts(report!);
                    await editorChecks.CheckStylesPopover(report!);
                    await editorChecks.CheckCanvasZoom(report!);
                    await editorChecks.CheckLiveCanvasOptions(report!);
                    await editorChecks.CheckCanvasColourPreview(report!);
                    editorChecks.CheckSessionAndClipboard();
                    await editorChecks.CheckScreenshotAndConnections(report!);
                    await editorChecks.CheckNewSettingsAndClear(report!);
                }
                Write(new { status = "passed", width = (int)window.ClientSize.Width, height = (int)window.ClientSize.Height, image = report + ".png", images });
                deadline.Cancel();
                desktop.Shutdown(0);
            }
            catch (Exception error)
            {
                Failed(error);
                desktop.Shutdown(1);
            }
        }
    }

    internal static void Failed(Exception error)
    {
        Console.Error.WriteLine(error);
        try { Write(new { status = "failed", error = error.ToString() }); }
        catch (Exception writeError) { Console.Error.WriteLine(writeError); }
        deadline.Cancel();
    }

    private static void Write(object value) => File.WriteAllText(report!, JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
}
