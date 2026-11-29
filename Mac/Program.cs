using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
namespace Screenshots.Mac;
internal static class Program
{
    [STAThread] public static int Main(string[] args)
    {
        if(args.Contains("--smoke-test"))return Smoke.Run();
        try { StartupCheck.Configure(args);return Build().StartWithClassicDesktopLifetime(args); }
        catch(Exception e)
        {
            if (StartupCheck.Active) { StartupCheck.Failed(e); return 1; }
            string log=Path.Combine(PlatformServices.Profile,"startup-error.log");
            try { Directory.CreateDirectory(PlatformServices.Profile);File.WriteAllText(log,e.ToString()); } catch { }
            Console.Error.WriteLine(e);
            try { Native.ss_error(e.Message+"\n\nDetails: "+log); } catch { }
            return 1;
        }
    }
    public static AppBuilder Build()=>AppBuilder.Configure<MacApp>().UseAvaloniaNative().UseSkia().With(new MacOSPlatformOptions { ShowInDock = true }).LogToTrace();
}
public sealed class MacApp:Application
{
    public override void Initialize(){Styles.Add(new FluentTheme());RequestedThemeVariant=Avalonia.Styling.ThemeVariant.Dark;}
    public override void OnFrameworkInitializationCompleted()
    {
        if(ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var window = new MainWindow(); desktop.MainWindow = window;
            desktop.ShutdownRequested += (_, _) => window.PrepareToQuit();
            if (StartupCheck.Active) StartupCheck.Observe(window, desktop);
        }
        base.OnFrameworkInitializationCompleted();
    }
}
