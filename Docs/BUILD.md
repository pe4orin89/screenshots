# Building Screenshots

## Editor

Requirements: Windows x64 and .NET SDK 10. `NuGet.Config` disables external package sources; the editor has no third-party NuGet dependencies. Packaging scripts also require Python 3.12+.

```powershell
dotnet build Screenshots.csproj -c Release --configfile NuGet.Config
.\build.ps1
.\build-standalone.ps1
```

`build.ps1` runs the automated checks and creates the regular package in `dist`. That package requires an installed .NET Desktop Runtime 10 x64.

`build-standalone.ps1` bundles .NET Runtime, Desktop Runtime and hostfxr for x64. By default, it uses the installed .NET directory. Pass `-RuntimeRoot <path>` to use an extracted Microsoft runtime directory containing `dotnet.exe`, matching .NET 10 Runtime and Desktop Runtime folders under `shared`, and the corresponding `host/fxr` folder.

The script verifies the extracted executable with an isolated profile, its bundled .NET/OCR and the four additional interface languages. Reports are written to `artifacts` and are excluded from the user download.

Global shortcuts, the clipboard and other desktop features depend on an interactive Windows session. Checks unavailable in the execution environment are reported as skipped.

## OCR

The `ocr` folder contains a prepared Tesseract 5.5.0 x64 engine, five language models and license notices. This is sufficient to build the editor. The engine accepts PNG input; Leptonica 1.85.0, libpng 1.6.44 and zlib 1.3.1 are linked statically.

To rebuild the engine, use the companion `Screenshots-0.11.1-OCR-Sources.zip` from Releases. Its version identifies the first release of the bundled OCR build.

1. Copy its four `source-archives` files into `artifacts/ocr-source-inputs`.
2. Install MSVC C++ Build Tools, Windows SDK, CMake/Ninja and Python 3.12+.
3. Run `python tools/build_minimal_ocr.py`. Use `--visual-studio PATH` for a different compiler installation.
4. Use `tools/stage_minimal_ocr.py` to prepare the OCR folder. Run it with `--help` to list its options.

The builder verifies pinned source SHA-256 hashes and does not download dependencies. Microsoft installers and SDKs are not included in the source archive. The recipe reproduces the component configuration; byte-for-byte identical output across different compilers or build dates is not promised.

See [THIRD-PARTY-LICENSES.md](THIRD-PARTY-LICENSES.md) for component terms.
