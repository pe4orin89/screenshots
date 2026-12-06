using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Screenshots.Views;

internal static class DialogUi
{
    public static TextBlock Label(string text)
    {
        var label = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 6) };
        label.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); return label;
    }
    public static Border Container(UIElement content)
    {
        var border = new Border { Child = content, Margin = new Thickness(12), CornerRadius = new CornerRadius(13), BorderThickness = new Thickness(1) };
        border.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush"); border.SetResourceReference(Border.BorderBrushProperty, "BorderBrush"); return border;
    }
    public static StackPanel Card(Panel parent, string title)
    {
        var body = new StackPanel();
        body.Children.Add(new TextBlock { Text = title, FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
        parent.Children.Add(new Border { Style = (Style)Application.Current.FindResource("PropertyCard"), Child = body }); return body;
    }
    public static Button Button(string text, Action click, bool accent = false)
    {
        var button = new Button { Content = text, Margin = new Thickness(0, 5, 8, 0), MinWidth = 85, MinHeight = 32 };
        if (accent) button.Style = (Style)Application.Current.FindResource("AccentButton");
        button.Click += (_, _) => click(); return button;
    }
    public static void Configure(Window window, string title, double width, double height)
    {
        Services.AppTheme.Apply(window);
        window.Title = title; window.MinWidth = Math.Min(width, 400); window.MinHeight = Math.Min(height, 250);
        window.Width = Math.Min(width, Math.Max(window.MinWidth, SystemParameters.WorkArea.Width - 40));
        window.Height = Math.Min(height, Math.Max(window.MinHeight, SystemParameters.WorkArea.Height - 56)); window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
    }
}

public sealed class InputDialog : Window
{
    private readonly TextBox _input;
    private readonly TextBlock _error;
    private readonly Button _save;
    private readonly Func<string, string?>? _validate;
    public string Value => _input.Text.Trim();
    public InputDialog(string title, string label, string value, Func<string, string?>? validate = null)
    {
        _validate = validate;
        DialogUi.Configure(this, title, 460, 240); ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.Height;
        var panel = new StackPanel { Margin = new Thickness(22) }; Content = DialogUi.Container(panel);
        panel.Children.Add(DialogUi.Label(label)); _input = new TextBox { Name = "DialogValueInput", Text = value }; panel.Children.Add(_input);
        _error = new TextBlock { Name = "InputValidationText", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed }; _error.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush"); panel.Children.Add(_error);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var cancel = DialogUi.Button(L.T("Отмена"), () => DialogResult = false); cancel.IsCancel = true; buttons.Children.Add(cancel);
        _save = DialogUi.Button(L.T("Сохранить"), () => { if (ValidateInput()) DialogResult = true; }, true); _save.Name = "InputSaveButton"; _save.IsDefault = true; buttons.Children.Add(_save); panel.Children.Add(buttons);
        _input.TextChanged += (_, _) => ValidateInput(); ValidateInput();
        Loaded += (_, _) => { _input.Focus(); _input.SelectAll(); };
    }
    internal bool ValidateInput()
    {
        string? error = _validate?.Invoke(Value); if (error == null && Value.Length == 0) error = L.T("Введите значение.");
        _error.Text = error ?? ""; _error.Visibility = error == null ? Visibility.Collapsed : Visibility.Visible; _save.IsEnabled = error == null; return error == null;
    }
}

public sealed class ResizeDialog : Window
{
    private readonly TextBox _width, _height;
    public int ImageWidth { get; private set; }
    public int ImageHeight { get; private set; }
    public ResizeDialog(int width, int height)
    {
        DialogUi.Configure(this, L.T("Размер изображения"), 480, 440);
        MinWidth = 400; MinHeight = 280; MaxHeight = Math.Max(300, SystemParameters.WorkArea.Height - 48);
        SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.CanResize;
        var layout = new Grid { Margin = new Thickness(20) };
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Content = DialogUi.Container(layout);
        var panel = new StackPanel();
        layout.Children.Add(new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        panel.Children.Add(new TextBlock { Text = L.T("Изменить размер"), FontSize = 20, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
        panel.Children.Add(DialogUi.Label(L.F("Исходный снимок: {0} × {1} px", width, height)));
        panel.Children.Add(DialogUi.Label(L.T("Ширина, px"))); _width = new TextBox { Text = width.ToString() }; panel.Children.Add(_width);
        panel.Children.Add(DialogUi.Label(L.T("Высота, px"))); _height = new TextBox { Text = height.ToString() }; panel.Children.Add(_height);
        var aspect = new CheckBox { Content = L.T("Сохранять пропорции"), IsChecked = true }; panel.Children.Add(aspect);
        bool sync = false;
        _width.TextChanged += (_, _) => { if (!sync && aspect.IsChecked == true && int.TryParse(_width.Text, out int w)) { sync = true; _height.Text = Math.Max(1, (int)Math.Round(w * height / (double)width)).ToString(); sync = false; } };
        _height.TextChanged += (_, _) => { if (!sync && aspect.IsChecked == true && int.TryParse(_height.Text, out int h)) { sync = true; _width.Text = Math.Max(1, (int)Math.Round(h * width / (double)height)).ToString(); sync = false; } };
        var error = DialogUi.Label(""); error.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush"); error.Visibility = Visibility.Collapsed;
        Grid.SetRow(error, 1); layout.Children.Add(error);
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        Grid.SetRow(footer, 2); layout.Children.Add(footer);
        var cancel = DialogUi.Button(L.T("Отмена"), () => DialogResult = false); cancel.Name = "ResizeCancelButton"; cancel.IsCancel = true; footer.Children.Add(cancel);
        var apply = DialogUi.Button(L.T("Применить"), () =>
        {
            try { ImageWidth = int.Parse(_width.Text); ImageHeight = int.Parse(_height.Text); Services.ImageOperations.ValidateSize(ImageWidth, ImageHeight); DialogResult = true; }
            catch { error.Text = L.T("Укажите корректные размеры, до 24 000 px по стороне."); error.Visibility = Visibility.Visible; }
        }, true);
        apply.Name = "ResizeApplyButton"; apply.IsDefault = true; footer.Children.Add(apply);
        KeyDown += (_, args) => { if (args.Key == Key.Escape) { DialogResult = false; args.Handled = true; } };
        Loaded += (_, _) => { _width.Focus(); _width.SelectAll(); };
    }
}

public sealed class PinWindow : Window
{
    private readonly Image _image;
    private readonly BitmapSource _source;
    private readonly ScrollViewer _viewer;
    private bool _fit = true;
    public PinWindow(BitmapSource image)
    {
        Services.AppTheme.Apply(this);
        _source = image;
        _image = new Image { Source = image, Stretch = Stretch.Uniform, Width = image.PixelWidth, Height = image.PixelHeight };
        Title = L.T("Закреплённый снимок"); Topmost = true; Width = Math.Min(image.PixelWidth + 24, 1000); Height = Math.Min(image.PixelHeight + 100, 800); MinWidth = 180; MinHeight = 140; WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var panel = new DockPanel { Margin = new Thickness(8) }; Content = panel;
        var toolbar = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 7) }; DockPanel.SetDock(toolbar, Dock.Top); panel.Children.Add(toolbar);
        var onTop = new ToggleButton { Name = "PinOnTopButton", Content = L.T("Поверх окон"), IsChecked = true, Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
        onTop.Checked += (_, _) => SetPinned(true); onTop.Unchecked += (_, _) => SetPinned(false); toolbar.Children.Add(onTop);
        var opacity = new Slider { Minimum = 0.2, Maximum = 1, Value = 1, Width = 60, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = L.T("Прозрачность") }; opacity.ValueChanged += (_, _) => Opacity = opacity.Value; toolbar.Children.Add(opacity);
        var fit = DialogUi.Button(L.T("Вписать"), () => { _fit = true; FitPreview(); }); fit.MinWidth = 0; fit.Padding = new Thickness(7, 5, 7, 5); fit.Margin = new Thickness(0, 0, 6, 0); fit.VerticalAlignment = VerticalAlignment.Center; toolbar.Children.Add(fit);
        var actualSize = DialogUi.Button("1:1", () => { _fit = false; _image.Width = _source.PixelWidth; _image.Height = _source.PixelHeight; }); actualSize.MinWidth = 40; actualSize.Padding = new Thickness(7, 5, 7, 5); actualSize.Margin = new Thickness(0, 0, 6, 0); actualSize.VerticalAlignment = VerticalAlignment.Center; toolbar.Children.Add(actualSize);
        var close = DialogUi.Button("×", Close); close.Style = (Style)Application.Current.FindResource("PopupCloseButton"); close.MinWidth = 26; close.Width = 26; close.Padding = new Thickness(0); close.Margin = new Thickness(0); close.VerticalAlignment = VerticalAlignment.Center; toolbar.Children.Add(close);
        MinWidth = 210; Width = Math.Max(MinWidth, Width);
        _viewer = new ScrollViewer { Content = _image, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }; panel.Children.Add(_viewer);
        _viewer.SizeChanged += (_, _) => { if (_fit) FitPreview(); };
        SourceInitialized += (_, _) => SetPinned(Topmost);
        Loaded += (_, _) => { SetPinned(Topmost); FitPreview(); };
        Deactivated += (_, _) => { if (Topmost) Services.Native.SetAlwaysOnTop(new WindowInteropHelper(this).Handle, true); };
        _image.MouseLeftButtonDown += (_, args) => { if (args.ClickCount == 2) Close(); else DragMove(); };
        _image.MouseWheel += (_, args) => { _fit = false; double factor = args.Delta > 0 ? 1.1 : 1 / 1.1; _image.Width = Math.Clamp(_image.Width * factor, 30, _source.PixelWidth * 5); _image.Height = _image.Width * _source.PixelHeight / _source.PixelWidth; args.Handled = true; };
    }
    internal bool SetPinned(bool enabled)
    {
        Topmost = enabled; IntPtr handle = new WindowInteropHelper(this).Handle;
        return handle == IntPtr.Zero || Services.Native.SetAlwaysOnTop(handle, enabled) && Services.Native.IsAlwaysOnTop(handle) == enabled;
    }
    private void FitPreview()
    {
        double width = Math.Max(1, _viewer.ViewportWidth - 4), height = Math.Max(1, _viewer.ViewportHeight - 4);
        double scale = Math.Min(1, Math.Min(width / _source.PixelWidth, height / _source.PixelHeight));
        _image.Width = _source.PixelWidth * scale; _image.Height = _source.PixelHeight * scale;
    }
}

public sealed class TextResultWindow : Window
{
    public TextResultWindow(string text)
    {
        DialogUi.Configure(this, L.T("Распознанный текст — локальное OCR"), 750, 590);
        var panel = new DockPanel { Margin = new Thickness(20) }; Content = DialogUi.Container(panel);
        var footer = new WrapPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) }; DockPanel.SetDock(footer, Dock.Bottom); panel.Children.Add(footer);
        var editor = new TextBox { Text = text, AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontSize = 16 };
        footer.Children.Add(DialogUi.Button(L.T("Копировать"), () => { try { Clipboard.SetText(editor.Text); } catch (Exception ex) { MessageDialog.Show(this, ex.Message); } }));
        footer.Children.Add(DialogUi.Button(L.T("Сохранить TXT"), () => { var file = new SaveFileDialog { Filter = L.T("Текст UTF-8|*.txt"), FileName = L.T("Распознанный текст.txt") }; if (file.ShowDialog(this) == true) File.WriteAllText(file.FileName, editor.Text); }));
        footer.Children.Add(DialogUi.Button(L.T("Закрыть"), Close)); panel.Children.Add(editor);
    }
}
