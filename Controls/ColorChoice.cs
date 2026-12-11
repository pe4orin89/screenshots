using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Screenshots.Services;
using Screenshots.Views;

namespace Screenshots.Controls;

public sealed class ColorChoice : StackPanel
{
    public static readonly DependencyProperty ColorHexProperty = DependencyProperty.Register(nameof(ColorHex), typeof(string), typeof(ColorChoice), new PropertyMetadata("#FF000000", (d, _) => ((ColorChoice)d).RefreshSelection()));
    public static readonly DependencyProperty CaptionProperty = DependencyProperty.Register(nameof(Caption), typeof(string), typeof(ColorChoice), new PropertyMetadata("", (d, e) => ((ColorChoice)d)._caption.Text = (string)e.NewValue));
    public static readonly RoutedEvent ColorSelectedEvent = EventManager.RegisterRoutedEvent(nameof(ColorSelected), RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(ColorChoice));
    private readonly TextBlock _caption = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _current = new() { Width = 30, Height = 19, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), Child = new Border { CornerRadius = new CornerRadius(3) } };
    private readonly WrapPanel _swatches = new() { MaxWidth = 208, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 2) };
    private readonly bool _compact;
    internal Button PaletteButton { get; }
    public string ColorHex { get => (string)GetValue(ColorHexProperty); set => SetValue(ColorHexProperty, value); }
    public string Caption { get => (string)GetValue(CaptionProperty); set => SetValue(CaptionProperty, value); }
    public Window? PickerOwner { get; set; }
    internal bool AllowAlpha { get; set; } = true;
    internal bool IsPickingColor { get; private set; }
    public event RoutedEventHandler ColorSelected { add => AddHandler(ColorSelectedEvent, value); remove => RemoveHandler(ColorSelectedEvent, value); }
    internal WrapPanel Swatches => _swatches;
    internal int SelectedSwatchCount => _swatches.Children.OfType<Button>().Count(b => b.BorderThickness.Left == 2);
    internal static Brush Checker(Color? overlay = null)
    {
        var drawing = new DrawingGroup(); using (var dc = drawing.Open())
        {
            dc.DrawRectangle(Brushes.WhiteSmoke, null, new Rect(0, 0, 10, 10));
            dc.DrawRectangle(Brushes.LightGray, null, new Rect(0, 0, 5, 5)); dc.DrawRectangle(Brushes.LightGray, null, new Rect(5, 5, 5, 5));
            if (overlay is Color color) dc.DrawRectangle(new SolidColorBrush(color), null, new Rect(0, 0, 10, 10));
        }
        var brush = new DrawingBrush(drawing) { TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, 10, 10), Stretch = Stretch.None }; brush.Freeze(); return brush;
    }
    public ColorChoice() : this(compact: false) { }

    internal ColorChoice(bool compact)
    {
        _compact = compact;
        _current.Background = Checker();
        _current.SetResourceReference(Border.BorderBrushProperty, "MutedBrush");
        PaletteButton = new Button { Content = L.T("Палитра…"), Padding = new Thickness(8, 4, 8, 4), MinHeight = 28, Margin = new Thickness(0, 0, 0, 1) };
        PaletteButton.Click += (_, _) =>
        {
            if (!ColorPickerDialog.TryParseHex(ColorHex, out var color)) return;
            var dialog = new ColorPickerDialog(color, AllowAlpha) { Owner = PickerOwner ?? Window.GetWindow(this) };
            IsPickingColor = true;
            try { if (dialog.ShowDialog() == true) Choose(dialog.SelectedColor.ToString()); }
            finally { IsPickingColor = false; }
        };
        var heading = new DockPanel();
        if (compact)
        {
            PaletteButton.Content = _current;
            PaletteButton.ToolTip = L.T("Палитра…");
            PaletteButton.Padding = new Thickness(5, 2, 5, 2);
            AutomationProperties.SetLabeledBy(PaletteButton, _caption);
            DockPanel.SetDock(PaletteButton, Dock.Right);
            heading.Children.Add(PaletteButton);
        }
        else
        {
            _current.ToolTip = L.T("Текущий цвет");
            DockPanel.SetDock(_current, Dock.Right);
            heading.Children.Add(_current);
        }
        heading.Children.Add(_caption);
        Children.Add(heading);
        if (!compact)
        {
            Children.Add(_swatches);
            Children.Add(PaletteButton);
        }
        ReloadPalette();
    }
    internal void Choose(string hex)
    {
        if (!ColorPickerDialog.TryParseHex(hex, out var color)) return;
        if (!AllowAlpha) color.A = 255;
        string normalized = color.ToString(); if (normalized == ColorHex) return;
        ColorHex = normalized; RaiseEvent(new RoutedEventArgs(ColorSelectedEvent, this));
    }
    internal void ReloadPalette()
    {
        if (_compact)
        {
            RefreshSelection();
            return;
        }
        _swatches.Children.Clear(); var colors = ColorPalette.Colors;
        for (int i = 0; i < colors.Length; i++)
        {
            int slot = i; string hex = colors[i]; var button = ColorPickerDialog.Swatch(hex); button.Width = button.Height = 21; button.Margin = new Thickness(0, 0, 5, 5); button.Tag = hex;
            button.Background = Checker((Color)ColorConverter.ConvertFromString(hex));
            button.Click += (_, _) => Choose(hex);
            var menu = new ContextMenu(); var replace = new MenuItem { Header = L.T("Заменить текущим цветом") }; var reset = new MenuItem { Header = L.T("Вернуть стандартный цвет") };
            replace.Click += (_, _) => SaveSlot(slot, false); reset.Click += (_, _) => SaveSlot(slot, true); menu.Items.Add(replace); menu.Items.Add(reset); button.ContextMenu = menu; _swatches.Children.Add(button);
        }
        RefreshSelection();
    }
    private void SaveSlot(int slot, bool reset)
    {
        try { if (reset) ColorPalette.Reset(slot); else if (ColorPickerDialog.TryParseHex(ColorHex, out var color)) ColorPalette.Replace(slot, color); }
        catch (Exception ex) { MessageDialog.Show(PickerOwner, L.T("Не удалось сохранить палитру: ") + ex.Message, L.T("Ошибка приложения"), MessageBoxButton.OK, MessageBoxImage.Warning); }
    }
    private void RefreshSelection()
    {
        if (!ColorPickerDialog.TryParseHex(ColorHex, out var selected)) return;
        ((Border)_current.Child).Background = new SolidColorBrush(selected);
        System.Windows.Automation.AutomationProperties.SetName(_current, L.T("Текущий цвет") + ": " + ColorHex);
        foreach (var button in _swatches.Children.OfType<Button>())
        {
            bool active = ColorPickerDialog.TryParseHex((string)button.Tag, out var color) && color == selected;
            button.BorderThickness = new Thickness(active ? 2 : .7); button.SetResourceReference(Button.BorderBrushProperty, active ? "AccentBrush" : "MutedBrush");
            System.Windows.Automation.AutomationProperties.SetItemStatus(button, active ? L.T("Выбран") : "");
        }
    }
}
