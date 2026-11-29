using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Screenshots.Services;

namespace Screenshots.Views;

public sealed class HelpWindow : Window
{
    private readonly HelpSection[] _sections = HelpContent.Create();
    private readonly ListBox _categories = new() { Name = "HelpCategories", BorderThickness = new Thickness(0), Background = Brushes.Transparent, Margin = new Thickness(0, 0, 14, 0) };
    private readonly TextBox _search = new() { Name = "HelpSearchInput", Padding = new Thickness(9, 6, 9, 6), Margin = new Thickness(0, 0, 0, 14) };
    private readonly StackPanel _body = new() { Name = "HelpBody" };
    public HelpWindow()
    {
        DialogUi.Configure(this, L.T("Справка редактора"), 880, 720); MinWidth = 660; MinHeight = 420;
        var root = new Grid { Margin = new Thickness(18) }; root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); root.RowDefinitions.Add(new RowDefinition()); root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); Content = DialogUi.Container(root);
        var heading = new StackPanel(); root.Children.Add(heading);
        heading.Children.Add(new TextBlock { Text = L.T("Работа в редакторе"), FontSize = 22, FontWeight = FontWeights.SemiBold });
        heading.Children.Add(DialogUi.Label(L.T("Поиск по справке"))); heading.Children.Add(_search);
        _search.ToolTip = L.T("Например: палитра, текст, Ctrl+V");
        var columns = new Grid(); columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) }); columns.ColumnDefinitions.Add(new ColumnDefinition()); Grid.SetRow(columns, 1); root.Children.Add(columns);
        foreach (var section in _sections) _categories.Items.Add(new ListBoxItem { Content = new TextBlock { Text = section.Title, TextWrapping = TextWrapping.Wrap }, Padding = new Thickness(9, 10, 9, 10) });
        columns.Children.Add(_categories);
        var scroll = new ScrollViewer { Name = "HelpScroll", Content = _body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(0, 0, 9, 0) }; Grid.SetColumn(scroll, 1); columns.Children.Add(scroll);
        var close = DialogUi.Button(L.T("Закрыть"), Close); close.Name = "HelpCloseButton"; close.IsCancel = true; close.HorizontalAlignment = HorizontalAlignment.Right; close.Margin = new Thickness(0, 14, 0, 0); Grid.SetRow(close, 2); root.Children.Add(close);
        _search.TextChanged += (_, _) => { Render(); scroll.ScrollToTop(); };
        _categories.SelectionChanged += (_, _) => { if (_search.Text.Length > 0) _search.Text = ""; Render(); scroll.ScrollToTop(); };
        _categories.SelectedIndex = 0;
    }
    private void Render()
    {
        _body.Children.Clear(); string query = _search.Text.Trim(); int count = 0;
        foreach (var section in _sections)
        {
            if (query.Length == 0 && Array.IndexOf(_sections, section) != _categories.SelectedIndex) continue;
            var entries = section.Entries.Where(row => query.Length == 0 || (section.Title + " " + row.Shortcut + " " + row.Title + " " + row.Detail).Contains(query, StringComparison.CurrentCultureIgnoreCase)).ToArray();
            if (entries.Length == 0) continue;
            _body.Children.Add(new TextBlock { Text = section.Title, FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10) });
            foreach (var entry in entries)
            {
                var card = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
                var title = new Grid(); title.ColumnDefinitions.Add(new ColumnDefinition()); title.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                title.Children.Add(new TextBlock { Text = entry.Title, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 8, 0) });
                if (entry.Shortcut.Length > 0)
                {
                    var key = new Border { CornerRadius = new CornerRadius(5), Padding = new Thickness(7, 3, 7, 3), Child = new TextBlock { Text = entry.Shortcut, FontFamily = new FontFamily("Consolas"), FontSize = 11 } }; key.SetResourceReference(Border.BackgroundProperty, "InputBrush"); Grid.SetColumn(key, 1); title.Children.Add(key);
                }
                card.Children.Add(title); var detail = new TextBlock { Text = entry.Detail, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 0), LineHeight = 19 }; detail.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); card.Children.Add(detail); _body.Children.Add(card); count++;
            }
        }
        if (count == 0) _body.Children.Add(DialogUi.Label(L.T("Ничего не найдено. Попробуйте другое слово или сочетание клавиш.")));
    }
}
