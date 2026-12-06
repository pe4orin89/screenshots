using System.Globalization;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Screenshots.Mac.Core;
using static Screenshots.Mac.Dialogs;

namespace Screenshots.Mac;

public sealed partial class MainWindow
{
    private readonly CaptureHistory history = new(Path.Combine(PlatformServices.Profile, "history"));

    private void RecordImage(byte[] image, int width, int height)
    {
        if (!preferences.KeepHistory) return;
        try
        {
            byte[] png = image.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })
                ? image : RenderEngine.Png(new Document { ImagePng = image, Width = width, Height = height, CanvasColor = null });
            history.Add(png, preferences.HistoryLimit);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            SetStatus(Words.T("Could not save to history.") + " " + error.Message);
        }
    }

    private async Task ShowHistory()
    {
        var window = Dialogs.Window(this, "Screenshot history", history.List().Length == 0 ? 420 : 740, 510);
        var list = new ListBox
        {
            Height = Math.Min(330, BodyHeight(window, 170)),
            DisplayMemberBinding = new Binding(nameof(CaptureHistory.Entry.Label)), Background = Brushes.Transparent
        };
        var image = new Image { Stretch = Stretch.Uniform, MaxHeight = list.Height };
        var info = Hint("");
        var error = InlineError();
        var columns = new Grid { ColumnDefinitions = new ColumnDefinitions("200,*"), ColumnSpacing = 12 };
        Bitmap? bitmap = null;
        var open = Button("Open in editor", () =>
        {
            if (list.SelectedItem is CaptureHistory.Entry entry) window.Close(entry);
        });
        open.Classes.Add("primary");
        Button clear = null!, remove = null!;
        clear = Button("Clear history", () => _ = ClearHistory());
        clear.Foreground = EditorStyles.Current["Danger"];
        remove = Button("Delete screenshot", () =>
        {
            if (list.SelectedItem is not CaptureHistory.Entry entry) return;
            int index = list.SelectedIndex;
            history.Remove(entry);
            Refresh(index);
        });

        void PreviewEntry()
        {
            image.Source = null;
            bitmap?.Dispose();
            bitmap = null;
            error.IsVisible = false;
            open.IsEnabled = remove.IsEnabled = list.SelectedItem is CaptureHistory.Entry;
            if (list.SelectedItem is not CaptureHistory.Entry entry) return;
            try
            {
                using var stream = history.Open(entry);
                bitmap = Bitmap.DecodeToWidth(stream, 460);
                image.Source = bitmap;
            }
            catch (Exception exception) when (exception is IOException or ArgumentException or UnauthorizedAccessException)
            {
                open.IsEnabled = false;
                ShowError(error, exception.Message);
            }
        }

        void Refresh(int index = 0)
        {
            var items = history.List();
            info.Text = items.Length == 0 ? Words.T("No screenshots in history") : "";
            info.IsVisible = items.Length == 0;
            columns.IsVisible = open.IsVisible = remove.IsVisible = clear.IsVisible = items.Length > 0;
            list.ItemsSource = items;
            list.SelectedIndex = Math.Min(index, items.Length - 1);
            PreviewEntry();
        }

        async Task ClearHistory()
        {
            var confirm = Dialogs.Window(window, "Clear history", 390, 200);
            var delete = Button("Delete all", () => confirm.Close(true));
            delete.Foreground = EditorStyles.Current["Danger"];
            SetContent(confirm, Hint("Delete all screenshots from the local history?"),
                Row(Button("Cancel", () => confirm.Close()), delete));
            if (!await confirm.ShowDialog<bool>(window)) return;

            string? failure = null;
            try { history.Clear(); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { failure = exception.Message; }
            Refresh();
            if (failure != null) ShowError(error, failure);
        }

        list.SelectionChanged += (_, _) => PreviewEntry();
        list.DoubleTapped += (_, _) =>
        {
            if (open.IsEnabled && list.SelectedItem is CaptureHistory.Entry entry) window.Close(entry);
        };
        var preview = Preview(image);
        Grid.SetColumn(preview, 1);
        columns.Children.Add(Preview(list));
        columns.Children.Add(preview);
        var folder = Button("Open history folder", () => Run(async () =>
        {
            Directory.CreateDirectory(history.Folder);
            if (!await window.Launcher.LaunchUriAsync(new Uri(history.Folder)))
                throw new IOException(Words.T("Could not open the history folder."));
        }));
        var actions = new ScrollViewer
        {
            Content = Row(folder, remove, clear, Button("Cancel", () => window.Close()), open),
            HorizontalAlignment = HorizontalAlignment.Right,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        SetContent(window, new StackPanel { Spacing = 8, Children = { info, columns, error } }, actions);
        Refresh();
        CaptureHistory.Entry? selected;
        try { selected = await window.ShowDialog<CaptureHistory.Entry?>(this); }
        finally { bitmap?.Dispose(); }
        if (selected == null) return;
        using var file = history.Open(selected);
        using var bytes = new MemoryStream();
        await file.CopyToAsync(bytes);
        string time = selected.CapturedAt.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture);
        AddImage(bytes.ToArray(), Words.T("Screenshot") + " " + time, true, addToHistory: false);
    }
}
