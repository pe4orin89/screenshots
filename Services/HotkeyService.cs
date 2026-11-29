using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace Screenshots.Services;

public sealed record HotkeyStatus(string Action, string Gesture, bool Registered, string Message);

public sealed class HotkeyService : IDisposable
{
    public static readonly Dictionary<string, string> Actions = new()
    {
        ["region"] = L.T("Выделить область"), ["window"] = L.T("Активное окно"), ["monitor"] = L.T("Текущий монитор"), ["last"] = L.T("Снять ту же область")
    };
    private readonly IntPtr _window;
    private readonly HwndSource _source;
    private readonly Dictionary<int, string> _ids = new();
    public List<HotkeyStatus> Statuses { get; private set; } = new();
    public event Action<string>? Triggered;
    public HotkeyService(IntPtr window)
    {
        _window = window;
        _source = HwndSource.FromHwnd(window);
        _source.AddHook(MessageHook);
    }
    public void Register(Dictionary<string, string> hotkeys)
    {
        foreach (int id in _ids.Keys) Native.UnregisterHotKey(_window, id);
        _ids.Clear();
        Statuses.Clear();
        var seen = new HashSet<(uint, uint)>();
        int index = 1100;
        foreach (string action in Actions.Keys)
        {
            string gesture = hotkeys.TryGetValue(action, out string? value) ? value : "";
            if (string.IsNullOrWhiteSpace(gesture)) { Statuses.Add(new(action, gesture, false, L.T("Отключено"))); continue; }
            if (!TryParse(gesture, out uint modifiers, out uint key)) { Statuses.Add(new(action, gesture, false, L.T("Некорректное сочетание; F12 зарезервирована Windows"))); continue; }
            if (!seen.Add((modifiers, key))) { Statuses.Add(new(action, gesture, false, L.T("Совпадает с другой командой приложения"))); continue; }
            int id = index++;
            if (Native.RegisterHotKey(_window, id, modifiers | 0x4000, key))
            {
                _ids[id] = action;
                Statuses.Add(new(action, gesture, true, L.T("Работает")));
            }
            else
            {
                int error = Marshal.GetLastWin32Error();
                Statuses.Add(new(action, gesture, false, error == 1409 ? L.T("Занято Windows или другим приложением") : L.T("Windows отклонила регистрацию: ") + error));
            }
        }
    }
    public static bool TryParse(string gesture, out uint modifiers, out uint virtualKey)
    {
        modifiers = 0; virtualKey = 0;
        var parts = gesture.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return false;
        foreach (string part in parts[..^1])
        {
            switch (part.ToLowerInvariant())
            {
                case "ctrl": case "control": modifiers |= 2; break;
                case "alt": modifiers |= 1; break;
                case "shift": modifiers |= 4; break;
                case "win": case "windows": modifiers |= 8; break;
                default: return false;
            }
        }
        try
        {
            var converter = new KeyConverter();
            var key = (Key)converter.ConvertFromInvariantString(parts[^1])!;
            if (key is Key.None or Key.F12 or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return false;
            virtualKey = (uint)KeyInterop.VirtualKeyFromKey(key);
            return virtualKey > 0;
        }
        catch { return false; }
    }
    private IntPtr MessageHook(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == 0x0312 && _ids.TryGetValue(wParam.ToInt32(), out string? action))
        {
            handled = true;
            Triggered?.Invoke(action);
        }
        return IntPtr.Zero;
    }
    public void Dispose()
    {
        foreach (int id in _ids.Keys) Native.UnregisterHotKey(_window, id);
        _ids.Clear();
        _source.RemoveHook(MessageHook);
    }
}
