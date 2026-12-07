using System;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Screenshots.Models;

namespace Screenshots.Services;

public static class ProjectFile
{
    public static void Save(string path, DocumentSnapshot snapshot)
    {
        path = Path.GetFullPath(path);
        string temporary = Path.Combine(Path.GetDirectoryName(path)!, $"project-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var archive = ZipFile.Open(temporary, ZipArchiveMode.Create))
            {
                var objects = AnnotationAssets.Prepare(snapshot.Objects, (name, bytes) =>
                { using var entry = archive.CreateEntry("assets/" + name, CompressionLevel.NoCompression).Open(); entry.Write(bytes); });
                using (var image = archive.CreateEntry("image.png", CompressionLevel.NoCompression).Open())
                {
                    // WPF encoders require a seekable stream; ZIP entry streams are not seekable.
                    using var encoded = new MemoryStream();
                    var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(snapshot.Image)); encoder.Save(encoded);
                    encoded.Position = 0; encoded.CopyTo(image);
                }
                using var metadata = archive.CreateEntry("document.json").Open();
                JsonSerializer.Serialize(metadata, new DraftMetadata { ImageFile = "image.png", Objects = objects, CanvasColor = snapshot.CanvasColor });
            }
            File.Move(temporary, path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
    public static DocumentSnapshot Load(string path)
    {
        using var archive = ZipFile.OpenRead(path);
        var imageEntry = archive.GetEntry("image.png") ?? throw new InvalidDataException(L.T("В проекте отсутствует изображение."));
        var documentEntry = archive.GetEntry("document.json") ?? throw new InvalidDataException(L.T("В проекте отсутствует описание объектов."));
        if (imageEntry.Length > 400_000_000 || documentEntry.Length > 20_000_000) throw new InvalidDataException(L.T("Размер проекта превышает допустимый."));
        using var input = imageEntry.Open();
        using var buffer = new MemoryStream(); input.CopyTo(buffer); buffer.Position = 0;
        var decoder = BitmapDecoder.Create(buffer, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        var frame = decoder.Frames[0];
        ImageOperations.ValidateSize(frame.PixelWidth, frame.PixelHeight);
        var image = ImageOperations.Resize(frame, frame.PixelWidth, frame.PixelHeight);
        using var metadata = documentEntry.Open();
        var document = JsonSerializer.Deserialize<DraftMetadata>(metadata) ?? throw new InvalidDataException(L.T("Описание проекта повреждено."));
        var objects = AnnotationAssets.Restore(document.Objects, name =>
        {
            var entry = archive.GetEntry("assets/" + name) ?? throw new InvalidDataException(L.T("В проекте отсутствует вставленное изображение."));
            if (entry.Length > 400_000_000) throw new InvalidDataException(L.T("Слишком большое вложение проекта."));
            using var stream = entry.Open(); using var bytes = new MemoryStream(); stream.CopyTo(bytes); return bytes.ToArray();
        });
        return new DocumentSnapshot { Image = image, Objects = objects, CanvasColor = document.CanvasColor };
    }
}
