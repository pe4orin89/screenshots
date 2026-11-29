using System;
using System.Windows;
using System.Windows.Controls;

namespace Screenshots.Views;

public sealed class MessageDialog : Window
{
    private MessageBoxResult _result;
    private MessageDialog(Window? owner, string message, string title, MessageBoxButton buttons, MessageBoxImage image, MessageBoxResult defaultResult)
    {
        DialogUi.Configure(this, title, 520, 260); MinHeight = 0; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        if (owner?.IsVisible == true) Owner = owner; else WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShowInTaskbar = Owner == null;
        var root = new StackPanel { Margin = new Thickness(24) };
        Content = DialogUi.Container(root);
        var heading = new TextBlock { Text = title, FontSize = 20, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) };
        heading.SetResourceReference(TextBlock.ForegroundProperty, image is MessageBoxImage.Error ? "DangerBrush" : image is MessageBoxImage.Warning ? "WarningBrush" : "TextBrush");
        root.Children.Add(heading);
        var body = DialogUi.Label(message); body.FontSize = 13; body.LineHeight = 22; body.Margin = new Thickness(0);
        root.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 360 });
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) }; root.Children.Add(footer);
        MessageBoxResult[] choices = buttons switch
        {
            MessageBoxButton.OKCancel => new[] { MessageBoxResult.Cancel, MessageBoxResult.OK },
            MessageBoxButton.YesNo => new[] { MessageBoxResult.No, MessageBoxResult.Yes },
            MessageBoxButton.YesNoCancel => new[] { MessageBoxResult.Cancel, MessageBoxResult.No, MessageBoxResult.Yes },
            _ => new[] { MessageBoxResult.OK }
        };
        foreach (var choice in choices)
        {
            string label = choice switch { MessageBoxResult.Yes => L.T("Да"), MessageBoxResult.No => L.T("Нет"), MessageBoxResult.Cancel => L.T("Отмена"), _ => L.T("Понятно") };
            var button = DialogUi.Button(label, () => { _result = choice; DialogResult = true; }, choice is MessageBoxResult.Yes or MessageBoxResult.OK);
            button.IsDefault = defaultResult == choice || defaultResult == MessageBoxResult.None && choice == choices[^1];
            button.IsCancel = choice == MessageBoxResult.Cancel; footer.Children.Add(button);
        }
        Closing += (_, _) => { if (_result == MessageBoxResult.None) _result = buttons == MessageBoxButton.OK ? MessageBoxResult.OK : buttons == MessageBoxButton.YesNo ? MessageBoxResult.No : MessageBoxResult.Cancel; };
    }
    public static MessageBoxResult Show(Window? owner, string message, string? title = null, MessageBoxButton buttons = MessageBoxButton.OK, MessageBoxImage image = MessageBoxImage.None, MessageBoxResult defaultResult = MessageBoxResult.None)
    {
        var dialog = new MessageDialog(owner, message, title ?? L.T("Скриншоты"), buttons, image, defaultResult); dialog.ShowDialog(); return dialog._result;
    }
    public static MessageBoxResult Show(string message, string? title = null, MessageBoxButton buttons = MessageBoxButton.OK, MessageBoxImage image = MessageBoxImage.None) => Show(Application.Current.MainWindow, message, title, buttons, image);
}
