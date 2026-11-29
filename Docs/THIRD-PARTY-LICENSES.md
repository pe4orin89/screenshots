# Screenshots 0.12.2 — Third-party components

The original Screenshots editor code is licensed under MIT: Copyright (c) 2026 Pavel Shpagin. The full text is in `LICENSE`. Third-party components retain their own terms and are not relicensed under MIT.

## Bundled OCR

The `ocr` folder contains one native executable, `tesseract.exe` (3,371,520 bytes). Tesseract, Leptonica, libpng and zlib are linked statically. The executable's only direct PE import is the Windows system library `KERNEL32.dll`.

| Component | Version | License and included notices |
| --- | --- | --- |
| Tesseract | 5.5.0 | Apache-2.0; `ocr/licenses/Tesseract-Apache-2.0.txt` and AUTHORS |
| Leptonica | 1.85.0 | BSD-2-Clause; `ocr/licenses/Leptonica-BSD-2-Clause.txt` |
| libpng | 1.6.44 | PNG Reference Library License; `ocr/licenses/libpng-LICENSE.txt` and AUTHORS |
| zlib | 1.3.1 | zlib license; `ocr/licenses/zlib-LICENSE.txt` |
| Language models: rus, eng, spa, fra, deu | Files pinned by SHA-256 | Apache-2.0; license text included; upstream: tessdata_fast |
| Microsoft STL compiler headers | MSVC 14.51.36231 | Apache-2.0 WITH LLVM-exception; `ocr/licenses/Microsoft-STL-Apache-LLVM.txt` |
| Microsoft C/C++ release runtime, statically linked | MSVC 14.51.36231 | Separate Microsoft Software License Terms; copyright and vendor license reference in `ocr/licenses/Microsoft-C-Runtime-NOTICE.txt` |

Static linking does not remove the libraries' license requirements. Optional TIFF/JBIG, GIF/JPEG/WebP/OpenJPEG, libarchive, curl, OpenMP, training and test utilities are disabled in this OCR build. The editor converts its OCR input to PNG.

The companion **Screenshots-0.11.1-OCR-Sources.zip** contains the original source archives, builder, open-source licenses and build configuration. Its SHA-256 is `12f7f72502b3c6fa6926b64fbe789900baa66c6915afc52bfaa74cbbf4389ce7`. Include this companion with the release assets. The OCR engine used by Screenshots 0.12.2 is unchanged from that build.

`ocr/components.json` records each distributed OCR file, its SHA-256 and native imports. The source companion includes the build record with the compiler, Windows SDK, source hashes and commands. Upstream archives are preserved unchanged; their source and build files retain their respective licenses. The builder performs no downloads. Identical output across different compilers or build dates is not guaranteed.

## Microsoft .NET and runtime terms

The standalone package includes Microsoft .NET Runtime, Desktop Runtime and hostfxr for x64. These Windows binaries are provided under the accompanying **Microsoft .NET Library License**, rather than being covered solely by the MIT license of the editor. The original full `runtime/LICENSE.txt` and `runtime/ThirdPartyNotices.txt` are retained unchanged.

Microsoft runtime components remain subject to their own use and redistribution terms. The package does not include the compiler, SDK, Visual Studio, debug runtime or VC Redistributable installer. The statically linked C++ runtime is updated by rebuilding the OCR executable.

`THIRD-PARTY-TERMS.txt` distinguishes the editor's MIT license from third-party terms. Fonts are not distributed; the editor uses fonts installed in Windows. The editor has no third-party NuGet dependencies. Images or other assets supplied by users may have their own copyright holders.

## Upstream and license references

- Tesseract: https://github.com/tesseract-ocr/tesseract/tree/5.5.0
- Language models: https://github.com/tesseract-ocr/tessdata_fast
- Leptonica: https://github.com/DanBloomberg/leptonica/tree/1.85.0
- libpng: https://github.com/pnggroup/libpng/tree/v1.6.44
- zlib: https://github.com/madler/zlib/tree/v1.3.1
- Microsoft STL: https://github.com/microsoft/STL/blob/main/LICENSE.txt
- Microsoft C++ runtime: https://aka.ms/VCRedistLicense
- Microsoft compiler terms and redistribution guidance: https://visualstudio.microsoft.com/license-terms/ and https://learn.microsoft.com/visualstudio/releases/2026/redistribution
- Microsoft static deployment guidance: https://learn.microsoft.com/cpp/windows/deployment-in-visual-cpp#static-linking
- .NET license information: https://github.com/dotnet/core/blob/main/license-information.md and https://dotnet.microsoft.com/en-us/dotnet_library_license.htm

This inventory describes Screenshots 0.12.2. It does not change the component terms of other releases. Keep the original vendor license texts and notices included with the package.
