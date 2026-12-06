using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Screenshots.Mac;

public sealed partial class MainWindow
{
    private record CaptureHotkey(string Text, byte Letter, KeyModifiers Modifiers, PhysicalKey Key);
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
        // A saved Preview 3 profile has three entries. Preserve those bindings.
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
            var parts = text?.Split('+', StringSplitOptions.TrimEntries);
            if (parts == null || parts.Length < 2) return null;
            string letter = parts[^1].ToUpperInvariant();
            if (letter.Length != 1 || letter[0] is < 'A' or > 'Z') return null;

            KeyModifiers modifiers = KeyModifiers.None;
            foreach (string part in parts[..^1])
            {
                var flag = HotkeyModifiers.FirstOrDefault(modifier => modifier.Name.Equals(part, StringComparison.OrdinalIgnoreCase)).Flag;
                if (flag == KeyModifiers.None || (modifiers & flag) != 0) return null;
                modifiers |= flag;
            }
            if (modifiers == KeyModifiers.Shift ||
                parsed.Any(previous => previous.Letter == letter[0] && previous.Modifiers == modifiers)) return null;

            string canonical = string.Join("+", HotkeyModifiers.Where(modifier => modifiers.HasFlag(modifier.Flag))
                .Select(modifier => modifier.Name).Append(letter));
            parsed.Add(new(canonical, (byte)letter[0], modifiers, Enum.Parse<PhysicalKey>(letter)));
        }
        return parsed.ToArray();
    }

    private static TextBox ShortcutRecorder(string title, string initial, Action recorded)
    {
        var input = new TextBox { Text = initial, IsReadOnly = true };
        Avalonia.Automation.AutomationProperties.SetName(input, title);
        input.AddHandler(InputElement.KeyDownEvent, (_, key) =>
        {
            string letter = key.PhysicalKey.ToString();
            if (letter.Length != 1 || letter[0] is < 'A' or > 'Z') return;
            key.Handled = true;
            if ((key.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Meta)) == 0) return;
            input.Text = string.Join("+", HotkeyModifiers.Where(modifier => key.KeyModifiers.HasFlag(modifier.Flag))
                .Select(modifier => modifier.Name).Append(letter));
            recorded();
        }, RoutingStrategies.Tunnel);
        return input;
    }

    private void RegisterCaptureHotkeys()
    {
        if (!IsMainEditor) { mainEditor.RegisterCaptureHotkeys(); return; }
        if (StartupCheck.Active) return;
        nativeShortcut ??= index => Dispatcher.UIThread.Post(() => CaptureInActiveEditor(index));
        byte[] letters = captureHotkeys.Select(shortcut => shortcut.Letter).ToArray();
        byte[] flags = captureHotkeys.Select(shortcut =>
        {
            int mask = 0;
            for (int i = 0; i < HotkeyModifiers.Length; i++)
                if (shortcut.Modifiers.HasFlag(HotkeyModifiers[i].Flag)) mask |= 1 << i;
            return (byte)mask;
        }).ToArray();
        registeredHotkeys = Native.ss_hotkeys_start(nativeShortcut, letters, flags);
    }
}
