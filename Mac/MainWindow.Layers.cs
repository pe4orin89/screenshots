using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Screenshots.Mac.Core;

namespace Screenshots.Mac;

public sealed partial class MainWindow
{
    private Flyout ShowLayers(Button anchor)
    {
        scene.FinishText(true);
        var panel = new StackPanel { Width = 330, Spacing = 10 };
        var caption = new TextBlock { FontSize = 11, Foreground = Palette["Muted"] };
        var list = new ListBox { MinHeight = 60, MaxHeight = 300, Background = Palette["Input"], BorderBrush = Palette["Divider"], BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10) };
        list.ItemTemplate = new FuncDataTemplate<Mark>((mark, _) => {
            if (mark == null) return new TextBlock();
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Margin = new Thickness(4, 5) };
            row.Children.Add(new EditorIcon(mark.Tool == Tool.ProcessConnector ? "connector" : mark.Tool.ToString().ToLowerInvariant(), 18) { Margin = new Thickness(0, 0, 10, 0) });
            var text = new StackPanel { Spacing = 2 };
            string name = mark.IsScreenshotLayer ? Words.T("Background") : mark.Tool is Tool.Text or Tool.ProcessBlock ? mark.Text.Replace('\n', ' ') : Words.T(ToolName(mark.Tool));
            text.Children.Add(new TextBlock { Text = string.IsNullOrWhiteSpace(name) ? Words.T(ToolName(mark.Tool)) : name, MaxWidth = 220, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 12 });
            text.Children.Add(new TextBlock { Text = Words.T(ToolName(mark.Tool)), Foreground = Palette["Muted"], FontSize = 11 });
            Grid.SetColumn(text, 1); row.Children.Add(text);
            var colour = new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(Color.Parse(mark.Color)), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(colour, 2); row.Children.Add(colour); return row;
        });
        Flyout? flyout = null;
        bool refreshing = false;
        Button backward = null!, forward = null!, delete = null!;
        void Refresh()
        {
            refreshing = true; var selected = Active.Selected;
            list.ItemsSource = Active.Objects.AsEnumerable().Reverse().ToArray(); list.SelectedItem = selected;
            caption.Text = Words.T("Objects") + " · " + Active.Objects.Count;
            int index = selected == null ? -1 : Active.Objects.IndexOf(selected);
            backward.IsEnabled = index > 0; forward.IsEnabled = index >= 0 && index < Active.Objects.Count - 1; delete.IsEnabled = selected != null;
            list.Height = Math.Clamp(Active.Objects.Count * 48 + 8, 60, 300);
            refreshing = false;
        }
        list.SelectionChanged += (_, _) => { if (refreshing) return; Active.SelectedId = (list.SelectedItem as Mark)?.Id; scene.InvalidateVisual(); RefreshControls(); Refresh(); };
        backward = Command("Move backward", "Move backward", () => { Reorder(-1); Refresh(); });
        forward = Command("Move forward", "Move forward", () => { Reorder(1); Refresh(); });
        delete = IconButton("trash", "Delete", () => { Active.Delete(); Rebuild(); Refresh(); }); delete.Classes.Add("close");
        panel.Children.Add(caption); panel.Children.Add(list);
        if (scene.HasScreenshot)
            panel.Children.Add(Command("Transform screenshot", "Transform screenshot", () => { flyout?.Hide(); BeginScreenshotTransform(); }, "crop"));
        panel.Children.Add(new Border { Height = 1, Background = Palette["Divider"] });
        panel.Children.Add(CompactRow(backward, forward, delete));
        Refresh(); return flyout = Options(anchor, "Layers", panel);
    }
}
