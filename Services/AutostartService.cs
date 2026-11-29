using System;
using System.IO;
using Microsoft.Win32;

namespace Screenshots.Services;

public static class AutostartService
{
    internal interface IRegistration
    {
        string? Command { get; }
        bool DisabledInWindows { get; }
        void Write(string command);
        void Remove();
        void RemoveLegacy();
    }
    private sealed class WindowsRegistration : IRegistration
    {
        private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public string? Command { get { using var key = Registry.CurrentUser.OpenSubKey(Run); return key?.GetValue("Screenshots") as string; } }
        public bool DisabledInWindows
        {
            get
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run");
                // StartupApproved is owned by Windows. Never delete or rewrite its state.
                // Recognised enabled states are 2 and 6; unknown states are left to Windows.
                bool Disabled(string name) => key?.GetValue(name) is byte[] state && state.Length > 0 && state[0] is not (2 or 6);
                return Disabled("Screenshots") || Command == null && Disabled("Scrrenshot");
            }
        }
        public void Write(string command) { using var key = Registry.CurrentUser.CreateSubKey(Run, true); key.SetValue("Screenshots", command); }
        public void Remove() { using var key = Registry.CurrentUser.OpenSubKey(Run, true); key?.DeleteValue("Screenshots", false); key?.DeleteValue("Scrrenshot", false); }
        public void RemoveLegacy() { using var key = Registry.CurrentUser.OpenSubKey(Run, true); key?.DeleteValue("Scrrenshot", false); }
    }
    internal static string ExpectedCommand(string executable, string dataDirectory)
    {
        if (executable.EndsWith("dotnet.exe", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException(L.T("Для настройки автозапуска запустите Screenshots.exe напрямую."));
        return $"\"{Path.GetFullPath(executable)}\" --tray --data-dir \"{Path.GetFullPath(dataDirectory)}\"";
    }
    internal static bool Reconcile(bool enabled, string executable, string dataDirectory, IRegistration registration)
    {
        if (!enabled) { registration.Remove(); return false; }
        if (registration.DisabledInWindows) return false;
        string expected = ExpectedCommand(executable, dataDirectory);
        if (!StringComparer.OrdinalIgnoreCase.Equals(registration.Command, expected)) registration.Write(expected);
        registration.RemoveLegacy(); return true;
    }
    public static string Status(bool wanted, string dataDirectory)
    {
        if (!wanted) return L.T("Автозапуск выключен");
        try
        {
            var registration = new WindowsRegistration();
            if (registration.DisabledInWindows) return L.T("Автозапуск отключён в Windows. Включите его в параметрах автозагрузки Windows.");
            return StringComparer.OrdinalIgnoreCase.Equals(registration.Command, ExpectedCommand(Environment.ProcessPath!, dataDirectory))
                ? L.T("Автозапуск настроен для текущей папки") : L.T("Запись автозапуска будет восстановлена при сохранении");
        }
        catch (Exception ex) { return L.T("Не удалось проверить автозапуск: ") + ex.Message; }
    }
    public static void Set(bool enabled, string dataDirectory)
    {
        string executable = Environment.ProcessPath ?? throw new InvalidOperationException(L.T("Не удалось определить путь EXE."));
        Reconcile(enabled, executable, dataDirectory, new WindowsRegistration());
    }
}
