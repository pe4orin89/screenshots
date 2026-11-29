using System;
using System.IO;
using System.Windows.Media.Imaging;
using Screenshots.Models;

namespace Screenshots.Services;

public static class DocumentOutput
{
    public static void Save(string path, DocumentSnapshot snapshot, Func<BitmapSource> render, int jpegQuality)
    {
        string extension = Path.GetExtension(path).ToLowerInvariant();
        if (extension == ".shot") { ProjectFile.Save(path, snapshot); return; }
        if (extension is not (".png" or ".jpg" or ".jpeg")) throw new InvalidOperationException(L.T("Выберите формат PNG, JPEG или редактируемый проект .shot."));
        string directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        string staging = Path.Combine(directory, "export-" + Guid.NewGuid().ToString("N") + extension);
        try { Storage.SaveImage(render(), staging, jpegQuality); File.Move(staging, path, true); }
        finally { if (File.Exists(staging)) File.Delete(staging); }
    }
}
