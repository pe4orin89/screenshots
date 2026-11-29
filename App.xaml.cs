using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using Screenshots.Services;
using Screenshots.Views;

namespace Screenshots;

public partial class App : Application
{
    private Mutex? _instance;
    public static Storage Store { get; private set; } = null!;
    public static AppSettings Settings { get; set; } = new();
    public static string DisplayVersion => typeof(App).Assembly.GetName().Version!.ToString(3);

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        int languageCheck = Array.IndexOf(e.Args, "--check-language");
        if (languageCheck >= 0 && languageCheck + 1 < e.Args.Length)
        {
            string checkRoot = DataLocation.Resolve(AppContext.BaseDirectory, e.Args);
            Store = new Storage(checkRoot); Settings = new AppSettings { Language = L.NormalizeId(e.Args[languageCheck + 1]) };
            L.Apply(Settings.Language); ThemeService.Apply("blue");
            Shutdown(Diagnostics.LocalizationChecks.Run(checkRoot)); return;
        }
        if (e.Args.Contains("--self-test"))
        {
            string root = DataLocation.Resolve(AppContext.BaseDirectory, e.Args);
            Store = new Storage(root); Settings = new AppSettings();
            int result = Diagnostics.SelfTest.Run(root);
            Shutdown(result);
            return;
        }
        bool first = true;
        if (!e.Args.Contains("--new-instance")) _instance = new Mutex(true, "Local\\Scrrenshot.Editor.Instance", out first);
        if (!first)
        {
            Native.RestoreExistingWindow();
            Shutdown();
            return;
        }
        try
        {
            string root = DataLocation.Resolve(AppContext.BaseDirectory, e.Args);
            LegacyProfileMigration.TryMigrate(root);
            Store = new Storage(root);
            Settings = Store.LoadSettings();
            L.Apply(Settings.Language);
            ThemeService.Apply(Settings.Theme);
            if (Settings.StartWithWindows)
            {
                try { AutostartService.Set(true, Store.Root); }
                catch (Exception ex) { Store.Log(ex); }
            }
            DispatcherUnhandledException += (_, args) =>
            {
                Store.Log(args.Exception);
                MessageDialog.Show(L.T("Не удалось выполнить действие. Проверьте статус сохранения вкладок внизу окна.\n\n") + args.Exception.Message, L.T("Ошибка приложения"), MessageBoxButton.OK, MessageBoxImage.Warning);
                args.Handled = true;
            };
            var main = new MainWindow(e.Args.Contains("--tray"));
            MainWindow = main;
            main.Show();
        }
        catch (Exception ex)
        {
            MessageDialog.Show(L.T("Не удалось запустить приложение:\n") + ex.Message, L.T("Скриншоты"), MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _instance?.Dispose();
        base.OnExit(e);
    }
}
