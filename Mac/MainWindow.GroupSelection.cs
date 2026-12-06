using Avalonia.Controls;
using Screenshots.Mac.Core;
using static Screenshots.Mac.Dialogs;

namespace Screenshots.Mac;

public sealed partial class MainWindow
{
    private async Task TransformSelection()
    {
        if (scene.GroupBounds() is not Box frame) return;
        var document = Active;
        var selected = document.SelectedIds.ToArray();
        var width = Number(frame.Width);
        var height = Number(frame.Height);
        var angle = Number(0);
        var error = InlineError();
        var window = Dialogs.Window(this, "Transform selection", 400, 260);
        var panel = new StackPanel
        {
            Spacing = 10,
            Children = { FormField("Width", width), FormField("Height", height), FormField("Rotate by (°)", angle), error }
        };
        SetContent(window, panel, Row(Button("Cancel", () => window.Close()), Button("Apply", () =>
        {
            try
            {
                double w = Read(width, 1, 16000), h = Read(height, 1, 16000), turn = Read(angle, -360, 360);
                if (Active == document && document.SelectedIds.SetEquals(selected)) scene.TransformGroup(w, h, turn);
                window.Close();
            }
            catch (ArgumentException exception) { ShowError(error, exception.Message); }
        })));
        await window.ShowDialog(this);
    }
}
