using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Screenshots.Mac;

public sealed partial class MainWindow
{
    private record CaptureHotkey(string Text, byte Code, KeyModifiers Modifiers, PhysicalKey Key);
    private CaptureHotkey[] captureHotkeys = [];
    private static readonly (string Name, KeyModifiers Flag)[] HotkeyModifiers =
    {
        ("Ctrl", KeyModifiers.Control), ("Option", KeyModifiers.Alt),
        ("Shift", KeyModifiers.Shift), ("Command", KeyModifiers.Meta)
    };

    private static CaptureHotkey[] DefaultCaptureHotkeys() =>
        ParseCaptureHotkeys(CaptureShortcuts.Select(action => action.DefaultGesture).ToArray())!;

    private static CaptureHotkey[] ReadCaptureHotkeys(string?[]? saved)
    {
        // Preview 3 stored three bindings. Keep those and add the repeat binding.
        if (saved is { Length: 3 })
            foreach (string repeat in new[] { CaptureShortcuts[3].DefaultGesture, "Ctrl+Option+Shift+R", "Ctrl+Option+Command+R", "Ctrl+Option+Shift+Command+R" })
                if (ParseCaptureHotkeys([.. saved, repeat]) is { } migrated) return migrated;
        return ParseCaptureHotkeys(saved) ?? DefaultCaptureHotkeys();
    }

    private static CaptureHotkey[]? ParseCaptureHotkeys(string?[]? values)
    {
        if (values?.Length != CaptureShortcuts.Length) return null;
        var parsed = new List<CaptureHotkey>();
        foreach (string? text in values)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                parsed.Add(new("", 0, KeyModifiers.None, PhysicalKey.None));
                continue;
            }
            var parts = text.Split('+', StringSplitOptions.TrimEntries);
            string name = parts[^1].ToUpperInvariant();
            if (!ShortcutKey(name, out byte code, out PhysicalKey key)) return null;

            KeyModifiers modifiers = KeyModifiers.None;
            foreach (string part in parts[..^1])
            {
                var flag = HotkeyModifiers.FirstOrDefault(modifier => modifier.Name.Equals(part, StringComparison.OrdinalIgnoreCase)).Flag;
                if (flag == KeyModifiers.None || (modifiers & flag) != 0) return null;
                modifiers |= flag;
            }

            if (!ShortcutModifiers(code, modifiers) || parsed.Any(previous => previous.Code == code && previous.Modifiers == modifiers))
                return null;
            parsed.Add(new(ShortcutText(name, modifiers), code, modifiers, key));
        }
        return parsed.ToArray();
    }

    private static bool ShortcutKey(string name, out byte code, out PhysicalKey key)
    {
        code = 0;
        key = PhysicalKey.None;
        if (name.Length == 1 && name[0] is >= 'A' and <= 'Z')
        {
            code = (byte)name[0];
            return Enum.TryParse(name, out key);
        }
        if (name.Length == 1 && name[0] is >= '0' and <= '9')
        {
            code = (byte)name[0];
            return Enum.TryParse("Digit" + name, out key);
        }
        if (name.StartsWith('F') && int.TryParse(name.AsSpan(1), out int function) && function is >= 1 and <= 20 &&
            Enum.TryParse(name, out key))
        {
            code = (byte)(128 + function);
            return true;
        }
        return false;
    }

    private static bool ShortcutModifiers(byte code, KeyModifiers modifiers) =>
        code > 128 || (modifiers & (KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Meta)) != 0;

    private static string ShortcutText(string key, KeyModifiers modifiers) =>
        string.Join("+", HotkeyModifiers.Where(modifier => modifiers.HasFlag(modifier.Flag)).Select(modifier => modifier.Name).Append(key));

    private static TextBox ShortcutRecorder(string title, string initial, Action recorded)
    {
        var input = new TextBox { Text = initial, IsReadOnly = true, Watermark = Words.T("Disabled") };
        Avalonia.Automation.AutomationProperties.SetName(input, title);
        input.AddHandler(InputElement.KeyDownEvent, (sender, key) =>
        {
            if (key.Key is Key.Back or Key.Delete && key.KeyModifiers == KeyModifiers.None)
            {
                key.Handled = true;
                input.Text = "";
                recorded();
                return;
            }
            string name = key.PhysicalKey.ToString();
            if (name.StartsWith("Digit", StringComparison.Ordinal)) name = name[5..];
            if (!ShortcutKey(name, out byte code, out _)) return;
            key.Handled = true;
            if (!ShortcutModifiers(code, key.KeyModifiers)) return;
            input.Text = ShortcutText(name, key.KeyModifiers);
            recorded();
        }, RoutingStrategies.Tunnel);
        return input;
    }

    private void RegisterCaptureHotkeys()
    {
        if (!IsMainEditor) { mainEditor.RegisterCaptureHotkeys(); return; }
        if (StartupCheck.Active) return;
        nativeShortcut ??= index => Dispatcher.UIThread.Post(() => CaptureInActiveEditor(CaptureShortcuts[index].Mode, true));
        byte[] keys = captureHotkeys.Select(shortcut => shortcut.Code).ToArray();
        byte[] flags = captureHotkeys.Select(shortcut =>
        {
            int mask = 0;
            for (int i = 0; i < HotkeyModifiers.Length; i++)
                if (shortcut.Modifiers.HasFlag(HotkeyModifiers[i].Flag)) mask |= 1 << i;
            return (byte)mask;
        }).ToArray();
        registeredHotkeys = Native.ss_hotkeys_start(nativeShortcut, keys, flags);
    }
}
