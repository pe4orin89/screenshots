using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Screenshots.Services;

namespace Screenshots.Diagnostics;

public static class OcrPackageChecks
{
    public static void Run(string root, Action<string, Action> check)
    {
        check("OCR contains its native dependency closure and all five language models with matching hashes", () =>
        {
            OcrService.ValidatePackage();
            string directory = Path.Combine(AppContext.BaseDirectory, "ocr");
            using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, "components.json")));
            var files = manifest.RootElement.GetProperty("files").EnumerateArray().ToArray();
            var included = files.Select(file => file.GetProperty("file").GetString()!).Where(name => !name.Contains('/') && !name.Contains('\\')).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var windows = new HashSet<string>(new[] { "advapi32.dll", "bcrypt.dll", "crypt32.dll", "gdi32.dll", "kernel32.dll", "msvcrt.dll", "user32.dll", "wldap32.dll", "ws2_32.dll" }, StringComparer.OrdinalIgnoreCase);
            int native = 0;
            foreach (var file in files)
            {
                string relative = file.GetProperty("file").GetString()!;
                string path = Path.GetFullPath(Path.Combine(directory, relative));
                if (!path.StartsWith(directory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("OCR manifest escaped its directory");
                if (!File.Exists(path) || !Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).Equals(file.GetProperty("sha256").GetString(), StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("OCR component missing or changed: " + relative);
                if (relative.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || relative.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) native++;
                if (relative.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || relative.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    var imports = NativeImports(path);
                    if (!imports.Order(StringComparer.OrdinalIgnoreCase).SequenceEqual(file.GetProperty("imports").EnumerateArray().Select(v => v.GetString()!).Order(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase)) throw new InvalidDataException("OCR imports differ from the manifest: " + relative);
                    foreach (string dependency in imports) if (!included.Contains(dependency) && !windows.Contains(dependency)) throw new InvalidDataException("External OCR dependency: " + relative + " -> " + dependency);
                }
            }
            if (native != 1 || Directory.EnumerateFiles(directory, "*.dll", SearchOption.AllDirectories).Any() || !manifest.RootElement.GetProperty("languages").EnumerateArray().Select(v => v.GetString()).Order().SequenceEqual(OcrService.SupportedLanguages.Order())) throw new InvalidDataException("Incomplete OCR package");
        });
        check("OCR always launches its bundled executable and models with an isolated native search path", () =>
        {
            string wrong = Path.Combine(root, "missing-system-ocr");
            string? previous = Environment.GetEnvironmentVariable("TESSDATA_PREFIX");
            try
            {
                Environment.SetEnvironmentVariable("TESSDATA_PREFIX", wrong);
                var info = OcrService.StartInfo();
                if (info.FileName != OcrService.EnginePath || info.WorkingDirectory != Path.GetDirectoryName(OcrService.EnginePath) || info.Environment["TESSDATA_PREFIX"] != "tessdata" || info.Environment["PATH"] != Environment.GetFolderPath(Environment.SpecialFolder.System)) throw new InvalidOperationException("OCR depends on a system installation");
                string[] args = info.ArgumentList.ToArray();
                if (args[0] != "stdin" || args[1] != "stdout" || args[Array.IndexOf(args, "--tessdata-dir") + 1] != "tessdata" || args[Array.IndexOf(args, "-l") + 1] != OcrService.LanguageArgument) throw new InvalidOperationException("OCR did not select the configured bundled models");
            }
            finally { Environment.SetEnvironmentVariable("TESSDATA_PREFIX", previous); }
        });
    }
    private static string[] NativeImports(string path)
    {
        using var stream = File.OpenRead(path); using var pe = new PEReader(stream); var header = pe.PEHeaders.PEHeader;
        if (header == null || pe.PEHeaders.CoffHeader.Machine != Machine.Amd64) throw new InvalidDataException("OCR component is not Windows x64: " + path);
        var names = new List<string>();
        void Read(DirectoryEntry directory, int step, int nameOffset, bool delayed)
        {
            if (directory.RelativeVirtualAddress == 0) return;
            var data = pe.GetSectionData(directory.RelativeVirtualAddress).GetContent(); int offset = 0;
            while (offset + step <= data.Length && data.AsSpan(offset, step).ToArray().Any(b => b != 0))
            {
                uint address = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset + nameOffset, 4));
                if (delayed && (BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset, 4)) & 1) == 0) address = checked((uint)(address - header.ImageBase));
                var name = pe.GetSectionData(checked((int)address)).GetContent(); int length = 0; while (length < name.Length && name[length] != 0) length++;
                if (length == name.Length) throw new InvalidDataException("Invalid OCR dependency name: " + path);
                names.Add(Encoding.ASCII.GetString(name.AsSpan(0, length))); offset += step;
            }
        }
        Read(header.ImportTableDirectory, 20, 12, false); Read(header.DelayImportTableDirectory, 32, 4, true); return names.ToArray();
    }
}
