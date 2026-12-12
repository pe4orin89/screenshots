using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using static Screenshots.Mac.Dialogs;

namespace Screenshots.Mac;

public sealed partial class MainWindow
{
    private async Task StitchImages()
    {
        var window = Dialogs.Window(this, "Stitch images", 440, 550);
        var files = new List<RenderEngine.StitchInput>();
        var list = new ListBox { Height = Math.Min(300, BodyHeight(window, 230)), Background = Brushes.Transparent };
        var image = new Image { Stretch = Stretch.Uniform, MaxHeight = list.Height };
        var direction = new ComboBox
        {
            ItemsSource = new[] { Words.T("Vertical"), Words.T("Horizontal") }, SelectedIndex = 0, MinWidth = 120
        };
        var gap = Number(12, 60);
        var empty = EmptyNotice("stitch", "Add images and arrange them in the order you want.");
        var info = Hint("Add images and arrange them in the order you want.");
        var error = InlineError();
        var columns = new Grid { ColumnDefinitions = new ColumnDefinitions("245,*"), ColumnSpacing = 12 };
        var layout = Row(direction, Label("Gap (px)"), gap);
        using var cancelled = new CancellationTokenSource();
        var token = cancelled.Token;
        Bitmap? bitmap = null;
        byte[]? result = null;
        int revision = 0;
        bool rendering = false;
        var open = Button("Open in editor", () => { if (result != null) window.Close(result); });
        Button generate = null!;
        generate = Button("Preview", () => _ = Generate());
        open.Classes.Add("primary");

        void Invalidate()
        {
            revision++;
            result = null;
            open.IsEnabled = false;
            image.Source = null;
            bitmap?.Dispose();
            bitmap = null;
            error.IsVisible = false;
            info.Text = Words.T("Add images and arrange them in the order you want.");
            empty.IsVisible = files.Count == 0;
            columns.IsVisible = layout.IsVisible = generate.IsVisible = open.IsVisible = info.IsVisible = files.Count > 0;
            if (files.Count > 0 && window.MinWidth < Math.Min(760, window.MaxWidth))
            {
                window.MinWidth = Math.Min(760, window.MaxWidth);
                window.Width = Math.Max(window.MinWidth, window.Width);
            }
            generate.IsEnabled = files.Count > 0 && !rendering;
        }

        void Refresh(int selection)
        {
            list.Items.Clear();
            for (int index = 0; index < files.Count; index++)
            {
                int position = index;
                var entry = files[position];
                var caption = new TextBox { Text = entry.Caption, Watermark = Words.T("Optional caption") };
                AutomationProperties.SetName(caption, Words.T("Optional caption"));
                caption.TextChanged += (_, _) =>
                {
                    if (position >= files.Count) return;
                    files[position] = entry with { Caption = caption.Text ?? "" };
                    Invalidate();
                };
                var name = new TextBlock { Text = Path.GetFileName(entry.Path), TextTrimming = TextTrimming.CharacterEllipsis };
                list.Items.Add(new ListBoxItem { Content = new StackPanel { Spacing = 5, Children = { name, caption } } });
            }
            list.SelectedIndex = Math.Min(selection, files.Count - 1);
            Invalidate();
        }

        void Move(int delta)
        {
            int from = list.SelectedIndex, to = from + delta;
            if (from < 0 || to < 0 || to >= files.Count) return;
            (files[from], files[to]) = (files[to], files[from]);
            Refresh(to);
        }

        async Task Generate()
        {
            if (rendering || files.Count == 0) return;
            if (!TryRead(gap, 0, 100, out double spacing) || spacing != Math.Truncate(spacing))
            {
                ShowError(error, "Enter a whole number from 0 to 100.");
                return;
            }
            rendering = true;
            Invalidate();
            int request = revision;
            var entries = files.ToArray();
            bool horizontal = direction.SelectedIndex == 1;
            try
            {
                var stitched = await Task.Run(() => RenderEngine.Stitch(entries, horizontal, (int)spacing, token), token);
                if (!window.IsVisible || request != revision) return;
                using var stream = new MemoryStream(stitched.Png);
                double scale = Math.Min(1, Math.Min(500d / stitched.Width, 330d / stitched.Height));
                bitmap = Bitmap.DecodeToWidth(stream, Math.Max(1, (int)(stitched.Width * scale)));
                image.Source = bitmap;
                result = stitched.Png;
                info.Text = $"{stitched.Width} × {stitched.Height} px";
                open.IsEnabled = true;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception exception)
            {
                if (window.IsVisible && request == revision) ShowError(error, exception.Message);
            }
            finally
            {
                rendering = false;
                generate.IsEnabled = files.Count > 0;
            }
        }

        direction.SelectionChanged += (_, _) => Invalidate();
        gap.TextChanged += (_, _) => Invalidate();
        var add = Button("Add files", () => Run(async () =>
        {
            var selected = await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = Words.T("Add files"), AllowMultiple = true,
                FileTypeFilter = [new FilePickerFileType(Words.T("Image")) { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp"] }]
            });
            if (!window.IsVisible) return;
            int firstNew = files.Count;
            foreach (var item in selected)
                if (item.TryGetLocalPath() is string path) files.Add(new(path, ""));
            if (files.Count > firstNew) Refresh(firstNew);
        }));
        add.Content = IconLabel("plus", Words.T("Add files"));
        var up = Button("Move up", () => Move(-1));
        var down = Button("Move down", () => Move(1));
        var remove = Button("Delete", () =>
        {
            int index = list.SelectedIndex;
            if (index < 0) return;
            files.RemoveAt(index);
            Refresh(index);
        });
        list.SelectionChanged += (_, _) => UpdateListActions();
        void UpdateListActions()
        {
            int index = list.SelectedIndex;
            up.IsEnabled = index > 0;
            down.IsEnabled = index >= 0 && index < files.Count - 1;
            remove.IsEnabled = index >= 0;
            up.IsVisible = down.IsVisible = remove.IsVisible = files.Count > 0;
        }

        var preview = Preview(image);
        Grid.SetColumn(preview, 1);
        columns.Children.Add(Preview(list));
        columns.Children.Add(preview);
        SetContent(window, new StackPanel
        {
            Spacing = 10,
            Children = { empty, Row(add, up, down, remove), columns, layout, info, error }
        }, Row(Button("Cancel", () => window.Close()), generate, open));
        Invalidate();
        UpdateListActions();
        byte[]? stitchedImage;
        try { stitchedImage = await window.ShowDialog<byte[]?>(this); }
        finally { cancelled.Cancel(); bitmap?.Dispose(); }
        if (stitchedImage != null) AddImage(stitchedImage, Words.T("Stitched image"), true);
    }
}
