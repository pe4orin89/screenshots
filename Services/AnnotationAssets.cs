using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;
using Screenshots.Models;

namespace Screenshots.Services;

public static class AnnotationAssets
{
    public static byte[] Encode(BitmapSource image)
    {
        using var output = new MemoryStream(); var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image)); encoder.Save(output); return output.ToArray();
    }
    public static BitmapSource Decode(byte[] png)
    {
        if (png.Length > 400_000_000) throw new InvalidDataException(L.T("Слишком большое изображение объекта."));
        using var input = new MemoryStream(png, false);
        var decoder = BitmapDecoder.Create(input, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var image = decoder.Frames[0]; ImageOperations.ValidateSize(image.PixelWidth, image.PixelHeight); image.Freeze(); return image;
    }
    public static bool ValidName(string? name) => name != null && Regex.IsMatch(name, @"^asset-[0-9a-f]{64}\.png$");
    public static List<Annotation> Prepare(IEnumerable<Annotation> objects, Action<string, byte[]> write)
    {
        var result = objects.Select(a => a.Clone()).ToList(); var written = new HashSet<string>();
        foreach (var annotation in result.Where(a => a.Tool == EditorTool.Image))
        {
            byte[] bytes = annotation.ImagePng ?? throw new InvalidDataException(L.T("Вставленное изображение недоступно."));
            string name = "asset-" + Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant() + ".png";
            annotation.ImageAsset = name;
            if (written.Add(name)) write(name, bytes);
        }
        return result;
    }
    public static List<Annotation> Restore(List<Annotation> objects, Func<string, byte[]> read)
    {
        var loaded = new Dictionary<string, byte[]>();
        foreach (var annotation in objects.Where(a => a.Tool == EditorTool.Image))
        {
            if (!ValidName(annotation.ImageAsset)) throw new InvalidDataException(L.T("Некорректный файл вставленного изображения."));
            if (!loaded.TryGetValue(annotation.ImageAsset!, out var bytes))
            { bytes = read(annotation.ImageAsset!); Decode(bytes); loaded[annotation.ImageAsset!] = bytes; }
            annotation.ImagePng = bytes;
        }
        return objects;
    }
    public static void WriteFile(string root, string name, byte[] bytes)
    {
        if (!ValidName(name)) throw new InvalidDataException();
        string path = Path.Combine(root, name);
        if (File.Exists(path)) return;
        string staging = path + ".tmp"; File.WriteAllBytes(staging, bytes); File.Move(staging, path, true);
    }
}
