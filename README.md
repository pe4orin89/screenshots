# Screenshots

An offline screenshot editor for Windows and macOS. Capture your screen, add annotations, sketch simple diagrams and save the result locally.

**[Windows 0.13.6](https://github.com/pe4orin89/screenshots/releases/tag/v0.13.6)** · **[macOS Preview 9](https://github.com/pe4orin89/screenshots/releases/tag/v0.13.0-preview.9)** · **[Report an issue](https://github.com/pe4orin89/screenshots/issues)**

![Screenshots editor in the blue theme](Docs/images/editor-blue-en.png)

## Features

- **Screen capture:** region, window, monitor, delay, repeat last region and configurable global shortcuts.
- **Annotations:** editable curved arrows, shapes, freehand drawing, highlights, text, step numbers, pixelation, blur and magnification.
- **Editable objects:** move, resize, rotate, duplicate, reorder, undo and redo. Copy editable selections within the editor and the complete image into other applications.
- **Tabs and canvases:** reorder tabs, drag them into separate windows and recover open documents on restart. Resize and rotate the screenshot layer using handles on the visible image. Change the canvas boundaries and background in the Image menu.
- **Simple diagrams:** rounded blocks with text and attached connectors that can be moved to different blocks.
- **Text tools:** fonts, sizes, outlines and saved styles. On Windows, Replace text suggests an installed font, weight and size based on the original lettering. Undo and redo edits in the dialog or reopen an applied replacement from Layers.
- **Shadows** are available for text and shapes on Windows and macOS. Drag the point on a dial to set the offset, then adjust colour, opacity, blur and spread.
- **Independent tool settings:** separate colours, fills and widths, with saved presets for every tool. Step numbers have separate numeral and circle colours.
- **Offline OCR:** English, Russian, Spanish, French and German. The standalone package needs no internet connection or separate Tesseract installation for OCR.
- **Export:** PNG, JPEG and editable `.shot` projects, plus image stitching and local history.
- **Appearance:** a movable tool island above the canvas, thin scrollbars and blue, graphite and light-grey themes. The interface supports English, Russian, Spanish, French and German.

[Graphite theme](Docs/images/editor-graphite-en.png) · [Light-grey theme](Docs/images/editor-light-en.png)

## macOS preview on Apple Silicon

**[Download the Preview 9 DMG](https://github.com/pe4orin89/screenshots/releases/download/v0.13.0-preview.9/Screenshots-0.13.0-preview.9-macOS-arm64.dmg)** · **[macOS guide](https://github.com/pe4orin89/screenshots/blob/macos-arm64-preview/Mac/README.md)**

Requires an Apple Silicon Mac running macOS 14 or later. Open the DMG and drag Screenshots into Applications. The macOS guide covers first-launch approval and screen capture permissions.

Preview 9 adds editable shadows to nine tools. Drag the dot on the dial to place the shadow, adjust colour, opacity, blur and spread, then save the result in a style or an editable `.shot` project. The movable toolbar highlights the active tool in all three themes.

![Screenshots Preview 9 for macOS in the blue theme](Docs/images/editor-macos-blue-en.png)

[Graphite theme on macOS](Docs/images/editor-macos-graphite-en.png) · [Light-grey theme on macOS](Docs/images/editor-macos-light-en.png) · [Styles menu on macOS](Docs/images/editor-macos-styles-en.png) · [Shadow controls on macOS](Docs/images/editor-macos-shadow-en.png)

## Tool gallery

The gallery shows the Windows editor.

### Annotate a screenshot

Point out details with editable arrows, shapes, highlights and numbered steps. Move or restyle each object after drawing it.

![Windows editor showing curved arrows, shapes, highlights and numbered steps](Docs/images/tools-annotations-en.png)

### Hide details

Apply pixelation or blur to a selected area and adjust the effect strength. The example uses sample data.

![Windows editor showing pixelation and blur applied to sample details](Docs/images/tools-redaction-en.png)

### Sketch a process

Create rounded blocks with editable text and connect them with arrows. Attached connectors follow when you move a block.

![Windows editor in the light-grey theme showing connected process blocks](Docs/images/tools-diagrams-en.png)

### Format text

Choose fonts, sizes, colours, outlines and backgrounds. Double-click a text object to edit it again, or save its appearance as a reusable style.

![Windows editor in the graphite theme showing editable text with different fonts, outlines and backgrounds](Docs/images/tools-text-en.png)

Enable **Shadow** in the tool options or style editor. Changes preview immediately and can be saved with a style or editable project. [Shadow controls in the Russian interface](Docs/images/text-shadow-options-ru.png)

### Start with a blank canvas

Sketch notes with text, shapes and freehand drawing, then expand the canvas as needed. The checkerboard indicates transparent areas and is not exported.

![Windows editor showing notes and drawings on a transparent canvas](Docs/images/tools-canvas-en.png)

## Get started on Windows

1. Download `Screenshots-0.13.6-Standalone-win-x64.zip` from **Assets**. [Windows release](https://github.com/pe4orin89/screenshots/releases/tag/v0.13.6)
2. Extract the entire folder and run `Screenshots.exe`.
3. If an earlier version is running, choose **Exit** from its system tray menu first.

The package is for Windows x64 and includes .NET Desktop Runtime and OCR. Keep all files together. Press **F1** for help. Choose the interface language in **Settings**; OCR languages are configured separately.

Settings, open tabs and history stay on your computer. The portable package uses a `data` folder beside the executable when that location is writable, otherwise it uses your Windows profile. The actual path is shown in Settings.

On first launch, the app uses your Windows display language when it is supported: English, Russian, Spanish, French or German. Unsupported or unavailable languages fall back to English. A language you choose in Settings is saved and takes precedence on subsequent launches.

## Useful shortcuts

| Action | Shortcut |
| --- | --- |
| Create a blank canvas | Ctrl+N |
| Open an image or project | Ctrl+O |
| Paste into the current tab | Ctrl+V |
| Paste into a new tab | Ctrl+Shift+V |
| Save | Ctrl+S |
| Undo | Ctrl+Z |
| Duplicate the selection | Ctrl+D |
| Zoom around the pointer | Ctrl+mouse wheel |
| Help | F1 |

Global capture shortcuts are configurable in Settings. OCR and font suggestions are approximate; review the result before saving.

## Build from source

You need Windows x64, .NET SDK 10 and Python 3.12+ for packaging. The repository includes the editor source, the prepared OCR engine and five language models.

```powershell
dotnet build Screenshots.csproj -c Release --configfile NuGet.Config
.\build.ps1
.\build-standalone.ps1
```

The first script runs the checks and builds the regular package. The second adds a local .NET runtime and verifies the extracted standalone package. See [build and OCR instructions](Docs/BUILD.md).

## License

The original editor code is licensed under **[MIT](LICENSE)**. Copyright (c) 2026 **Pavel Shpagin**.

OCR, language models and Microsoft runtime components retain their own licenses. See [third-party terms](THIRD-PARTY-TERMS.txt), the [component inventory](Docs/THIRD-PARTY-LICENSES.md), `ocr/licenses`, and the runtime notices included in the standalone download.
