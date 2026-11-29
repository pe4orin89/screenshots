using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Screenshots.Services;

namespace Screenshots.Views;

public sealed class StitchWindow : Window
{
    private sealed class Entry { public string Path { get; init; } = ""; public string Caption { get; set; } = ""; }
    private readonly List<Entry> _entries = new();
    private readonly ListBox _list = new();
    private readonly Image _preview = new() { Stretch = Stretch.Uniform, Margin = new Thickness(12) };
    private readonly TextBlock _message = DialogUi.Label(L.T("Добавьте изображения. Подписи необязательны; порядок можно менять."));
    public BitmapSource? Result { get; private set; }
    public StitchWindow()
    {
        DialogUi.Configure(this, L.T("Склейка изображений"), 950, 690);
        var root = new DockPanel { Margin = new Thickness(20) }; Content = DialogUi.Container(root);
        DockPanel.SetDock(_message, Dock.Top); root.Children.Add(_message);
        var bar = new WrapPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(bar, Dock.Top); root.Children.Add(bar);
        bar.Children.Add(DialogUi.Button(L.T("Добавить файлы"), AddFiles));
        var up = DialogUi.Button("↑", () => Move(-1)); up.MinWidth = 32; up.Padding = new Thickness(6); bar.Children.Add(up);
        var down = DialogUi.Button("↓", () => Move(1)); down.MinWidth = 32; down.Padding = new Thickness(6); bar.Children.Add(down);
        bar.Children.Add(DialogUi.Button(L.T("Удалить"), () => { if (_list.SelectedIndex >= 0) { _entries.RemoveAt(_list.SelectedIndex); Refresh(); } }));
        var footer = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) }; DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        var direction = new ComboBox { Name = "StitchDirection", ItemsSource = new[] { L.T("Вертикально"), L.T("Горизонтально") }, SelectedIndex = 0, Width = 135 }; footer.Children.Add(direction);
        var gapGroup = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        var gapLabel = new TextBlock { Name = "StitchGapLabel", Text = L.T("Отступ"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) }; gapLabel.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); gapGroup.Children.Add(gapLabel);
        var gap = new TextBox { Name = "StitchGapInput", Text = "12", Width = 48, MinHeight = 34, Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(0), VerticalAlignment = VerticalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center }; gapGroup.Children.Add(gap); footer.Children.Add(gapGroup);
        direction.SelectionChanged += (_, _) => Result = null; gap.TextChanged += (_, _) => Result = null;
        footer.Children.Add(DialogUi.Button(L.T("Предпросмотр"), () =>
        {
            try
            {
                if (!int.TryParse(gap.Text, out int space) || space < 0 || space > 100) throw new InvalidOperationException(L.T("Отступ: от 0 до 100 пикселей."));
                Result = ImageOperations.Combine(_entries.Select(i => Storage.LoadImage(i.Path)).ToList(), _entries.Select(i => i.Caption).ToList(), direction.SelectedIndex == 1, space);
                _preview.Source = Result; _message.Text = L.F("Результат: {0} × {1} px", Result.PixelWidth, Result.PixelHeight);
            }
            catch (Exception ex) { _message.Text = ex.Message; Result = null; }
        }));
        footer.Children.Add(DialogUi.Button(L.T("В редактор"), () => { if (Result != null) DialogResult = true; else _message.Text = L.T("Сначала создайте предпросмотр."); }, true));
        foreach (FrameworkElement control in footer.Children)
        {
            control.VerticalAlignment = VerticalAlignment.Center;
            if (control is Control input) { input.MinHeight = 34; input.Margin = new Thickness(0, 0, 12, 0); input.Padding = new Thickness(9, 5, 9, 5); input.VerticalContentAlignment = VerticalAlignment.Center; }
        }
        var grid = new Grid { Margin = new Thickness(0, 14, 0, 0) }; grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) }); grid.ColumnDefinitions.Add(new ColumnDefinition()); root.Children.Add(grid);
        grid.Children.Add(_list); Grid.SetColumn(_preview, 1); grid.Children.Add(_preview);
    }
    private void AddFiles()
    {
        var dialog = new OpenFileDialog { Filter = L.T("Изображения|*.png;*.jpg;*.jpeg;*.bmp"), Multiselect = true };
        if (dialog.ShowDialog(this) != true) return;
        foreach (string path in dialog.FileNames) _entries.Add(new Entry { Path = path });
        Refresh();
    }
    private void Move(int delta)
    {
        int source = _list.SelectedIndex, destination = source + delta;
        if (source < 0 || destination < 0 || destination >= _entries.Count) return;
        var item = _entries[source]; _entries.RemoveAt(source); _entries.Insert(destination, item); Refresh(); _list.SelectedIndex = destination;
    }
    private void Refresh()
    {
        Result = null; _list.Items.Clear();
        foreach (var entry in _entries)
        {
            var panel = new StackPanel(); panel.Children.Add(new TextBlock { Text = Path.GetFileName(entry.Path), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, 5) });
            var caption = new TextBox { Text = entry.Caption, ToolTip = L.T("Подпись под изображением") }; caption.TextChanged += (_, _) => { entry.Caption = caption.Text; Result = null; }; panel.Children.Add(caption);
            _list.Items.Add(new ListBoxItem { Content = panel });
        }
    }
}
