using System;
using System.Windows.Markup;

namespace Screenshots.Controls;

[MarkupExtensionReturnType(typeof(string))]
public sealed class LocalizeExtension : MarkupExtension
{
    public string Key { get; set; }
    public LocalizeExtension(string key) => Key = key;
    public override object ProvideValue(IServiceProvider serviceProvider) => Services.Localization.Key(Key);
}
