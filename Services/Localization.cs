using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Screenshots.Services;

public sealed record LanguageChoice(string Id, string Name)
{
    public override string ToString() => Name;
}

public static class Localization
{
    private static readonly Dictionary<string, string> English = Read("Strings.en.json");
    private static readonly Dictionary<string, string> Spanish = Read("Strings.es.json");
    private static readonly Dictionary<string, string> French = Read("Strings.fr.json");
    private static readonly Dictionary<string, string> German = Read("Strings.de.json");
    private static readonly Dictionary<string, string> XamlKeys = Read("XamlKeys.json");
    public static readonly LanguageChoice[] Choices = { new("ru", "Русский"), new("en", "English"), new("es", "Español"), new("fr", "Français"), new("de", "Deutsch") };
    public static string CurrentId { get; private set; } = "en";
    public static CultureInfo Culture => CultureInfo.GetCultureInfo(CurrentId switch { "en" => "en-US", "es" => "es-ES", "fr" => "fr-FR", "de" => "de-DE", _ => "ru-RU" });
    public static string NormalizeId(string? id) => id is "ru" or "en" or "es" or "fr" or "de" ? id : "en";
    public static string DetectSystemLanguage() => DetectSystemLanguage(GetUserDefaultUILanguage);
    internal static string DetectSystemLanguage(Func<ushort> getLanguage)
    {
        try { return NormalizeId(CultureInfo.GetCultureInfo(getLanguage()).TwoLetterISOLanguageName); }
        catch { return "en"; }
    }
    [DllImport("kernel32.dll")] private static extern ushort GetUserDefaultUILanguage();
    public static void Apply(string? id)
    {
        CurrentId = NormalizeId(id);
        CultureInfo.CurrentUICulture = CultureInfo.DefaultThreadCurrentUICulture = Culture;
        CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = Culture;
        if (System.Windows.Application.Current is { } app) app.Resources["CloseCaption"] = T("Закрыть");
        SetThreadUILanguage((ushort)Culture.LCID);
    }
    public static string T(string source)
    {
        var strings = CurrentId switch { "en" => English, "es" => Spanish, "fr" => French, "de" => German, _ => null };
        return strings != null && strings.TryGetValue(source, out string? translated) ? translated : source;
    }
    public static string F(string source, params object?[] values) => string.Format(Culture, T(source), values);
    public static string Key(string key) => T(XamlKeys.TryGetValue(key, out string? source) ? source : throw new InvalidDataException("Missing UI resource: " + key));
    internal static IReadOnlyDictionary<string, string> EnglishStrings => English;
    internal static IReadOnlyDictionary<string, string> SpanishStrings => Spanish;
    internal static IReadOnlyDictionary<string, string> Strings(string id) => id switch { "es" => Spanish, "fr" => French, "de" => German, _ => English };
    [DllImport("kernel32.dll")] private static extern ushort SetThreadUILanguage(ushort languageId);
    private static Dictionary<string, string> Read(string name)
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Screenshots.Resources." + name) ?? throw new FileNotFoundException("Missing UI resources", name);
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? throw new InvalidDataException("Empty UI resource: " + name);
    }
}
