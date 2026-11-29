using System;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;

namespace Screenshots.Services;

public static class AppIcon
{
    private static readonly Uri IconUri = new("pack://application:,,,/Assets/AppIcon.ico", UriKind.Absolute);
    public static BitmapSource WindowImage
    {
        get { var image = BitmapFrame.Create(IconUri); image.Freeze(); return image; }
    }
    public static Icon Create()
    {
        var resource = Application.GetResourceStream(IconUri) ?? throw new FileNotFoundException(L.T("Отсутствует иконка приложения."));
        using var stream = resource.Stream;
        using var icon = new Icon(stream, new System.Drawing.Size(32, 32));
        return (Icon)icon.Clone();
    }
    public static void Save(string path)
    {
        var resource = Application.GetResourceStream(IconUri) ?? throw new FileNotFoundException(L.T("Отсутствует иконка приложения."));
        using var stream = resource.Stream; using var output = File.Create(path); stream.CopyTo(output);
    }
}
