# Screenshots {{VERSION}}

An offline screenshot editor for Windows x64. Interface and OCR languages: English, Russian, Spanish, French and German.

## Start the application

Extract the entire folder and run **Screenshots.exe**. Exit any earlier instance from its system tray menu first. Keep the executable together with the other files and folders.

The **Standalone** package includes .NET and OCR. OCR needs no internet connection, installed Tesseract or Windows OCR language packs. The smaller **Windows** package without Standalone in its name requires .NET Desktop Runtime 10 x64.

Press **F1** for help. On first launch, the interface follows your Windows display language when supported; otherwise it uses English. Choose a language in **Settings** to override the automatic choice. Saved choices are kept on later launches. OCR languages are selected separately.

## Canvas and tabs

- Drag the grip on the left of the tool island to move it. Double-click the grip to restore its position.
- Choose **Select area to copy** on the island to mark a region. Ctrl+C copies the region for pasting as an image layer in the editor. Other apps receive the full screenshot.
- Open **Image** on the island to stitch images, resize the canvas or transform the screenshot layer. Hold Shift while resizing the screenshot to keep its proportions.
- Select the text or its patch in **Layers**, then choose **Edit text replacement…** to reopen an applied replacement.
- In **Replace text**, use the arrows in the footer or Ctrl+Z and Ctrl+Y to undo and redo edits in the dialog. Adjust text softening in 0.05 px steps.
- Drag tabs to reorder them or pull a tab away from the strip to open it in a separate window.

## Tool settings and styles

- With nothing selected, colour, fill, width and other edits configure the active tool.
- With an object selected, edits affect that object. The tool settings for subsequent drawing stay unchanged.
- **Styles → Remember for this tool** copies the selected object's appearance into that tool's settings.
- **Shared tool colours** in the Colour popup shares colour and fill across tools. Turning it off restores their individual colours. Clear the selection, or press the active tool button again, before switching this mode.
- A saved preset contains settings for all tools. Choose a tool in the style card to edit its settings. Selecting a preset loads drawing defaults; **Apply to selection** updates existing selected objects.
- Step numbers have separate **Number colour** and **Circle colour** settings. Both are stored in styles.
- Use **Shadow** in the tool options or style editor to add a shadow to text or a shape. Drag the point on the dial to move the shadow. Colour, opacity, blur and spread have their own controls. **Cancel** restores the previous appearance.

For a quick check, set arrows to red and rectangles to blue. Each tool should retain its own appearance when you switch between them.

## Shortcuts

Ctrl+N: blank canvas. Ctrl+O: open. Ctrl+V: paste into the current tab. Ctrl+Shift+V: paste into a new tab. Ctrl+S: save. Ctrl+Z: undo. Ctrl+mouse wheel: zoom around the pointer. F1: help.

## Your data

Settings and tabs are stored in `data` beside the executable when that folder is writable, otherwise in your Windows profile. The exact path appears in Settings. Exit the application before transferring an existing data folder when updating. This download contains no personal settings or screenshots.

## Licenses

MIT License — Copyright (c) 2026 Pavel Shpagin. Third-party components retain their own licenses. See `LICENSE`, `THIRD-PARTY-TERMS.txt`, `THIRD-PARTY-LICENSES.md` and `ocr/licenses`. The standalone package also includes Microsoft .NET license notices in `runtime`.
