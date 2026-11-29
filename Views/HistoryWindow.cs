using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Screenshots.Services;

namespace Screenshots.Views;

public sealed class HistoryWindow : Window
{
    public string? SelectedPath { get; private set; }
    public HistoryWindow(Storage storage)
    {
        DialogUi.Configure(this, L.T("История снимков"), 920, 650);
        var root = new DockPanel { Margin = new Thickness(20) }; Content = DialogUi.Container(root);
        var buttons = new WrapPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; DockPanel.SetDock(buttons, Dock.Bottom); root.Children.Add(buttons);
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 12) }; grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(315) }); grid.ColumnDefinitions.Add(new ColumnDefinition()); root.Children.Add(grid);
        var list = new ListBox { ItemsSource = storage.History(), DisplayMemberPath = "Date" }; grid.Children.Add(list);
        var preview = new Image { Stretch = Stretch.Uniform, Margin = new Thickness(16, 0, 0, 0) }; Grid.SetColumn(preview, 1); grid.Children.Add(preview);
        list.SelectionChanged += (_, _) => { if (list.SelectedItem is HistoryItem item) { try { preview.Source = Storage.LoadImage(item.Path); } catch (Exception ex) { MessageDialog.Show(this, ex.Message); } } };
        void Open() { if (list.SelectedItem is HistoryItem item) { SelectedPath = item.Path; DialogResult = true; } }
        list.MouseDoubleClick += (_, _) => Open();
        buttons.Children.Add(DialogUi.Button(L.T("Открыть папку"), () => Native.OpenDirectory(storage.HistoryDirectory)));
        buttons.Children.Add(DialogUi.Button(L.T("Удалить снимок"), () => { if (list.SelectedItem is HistoryItem item) { File.Delete(item.Path); list.ItemsSource = storage.History(); preview.Source = null; } }));
        buttons.Children.Add(DialogUi.Button(L.T("Открыть в редакторе"), Open, true));
        if (list.Items.Count > 0) list.SelectedIndex = 0;
    }
}
