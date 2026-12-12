# Screenshots for Apple Silicon — development preview

**[Download Screenshots 0.13.0 Preview 9](https://github.com/pe4orin89/screenshots/releases/tag/v0.13.0-preview.9)** for Apple Silicon and macOS 14 or later.

## Preview 9

- The floating toolbar uses a solid accent for the selected tool. The three themes have distinct blue, mint and teal accents. Settings shows a small preview of each theme. Choose one and click **Apply**.
- Tabs, menus, dialogs and the style editor share the same controls. The tool island respects Reduce Transparency and the interface reads Reduce Motion on startup.
- Undo and Redo reflect the active tab’s edit history. The status line and zoom field show the same percentage. The text replacement preview fits large and multiline text without changing its actual position or size.

### Shadows

- Add a shadow to text, steps, arrows, lines, rectangles, ellipses, pen strokes, highlights and process blocks. Open **Shape**, **Text options** or **Colour → Outline and shadow** for the highlighter. Enable **Shadow** and drag the dot to set the offset. Arrow keys move it by one pixel, Shift by five, and Home resets the offset.
- Choose a colour and adjust opacity, spread and blur. Selected objects preview the changes on the canvas. Apply commits one undo step. The style card keeps its preview visible as you edit each tool.

## Preview 7

- Drag the dotted handle to move the tool island. Double-click it to reset. Select an area to copy beside the pointer, and type a percentage in the zoom field.
- Copy areas and editable groups within Screenshots. Other apps receive the complete image. Reopen a closed tab with Command+Shift+T. Restarting restores the active tab and its save path.
- A new capture opens with its screenshot on a Background layer and the canvas size and colour stored separately. Opening an older project turns its embedded screenshot into an editable layer. Select the layer in **Layers** to resize it while keeping the canvas size. Hold Shift to preserve proportions in both layer resizing and **Transform screenshot**.
- In Settings, set the export format and JPEG quality, open the data folder, choose any combination of OCR languages and disable individual shortcuts. To save a custom palette colour, right-click a swatch and choose **Save current colour here**.
- The Styles popover shows up to five saved styles at once. Scroll the list to reach additional styles.

## Highlights in Preview 4

- **Repeat last area.** Capture a region once, then choose **Repeat last area** in the capture menu or press **Control + Option + R**. The app remembers the screen rectangle across launches. If the saved rectangle is outside the connected displays, the command opens area selection again. The shortcut can be recorded in Settings.
- **Stitch images.** Open **Image → Stitch images**, add files, then arrange them vertically or horizontally. Set the gap and add captions if needed. Preview the result and open it as a new tab.
- **Screenshot history.** Open **More → Screenshot history** to preview, reopen or delete entries. Use **Clear history** to delete the archive after confirmation. Captures, imported or pasted images, and stitching results are added immediately. Open tabs are saved separately. Under **Settings → History**, turn recording on or off and choose a limit of 1–1000 items. The default limit is 100.
- **Similar fonts.** When replacing text in an image, offline OCR locates the original lettering. The editor compares it with installed fonts and suggests a family, size and style. Choose another suggestion or adjust the settings manually.
- **Tabs and separate windows.** Drag a tab title along the tab bar to reorder it. Pull it down away from the bar or outside the editor and release it to open a separate window. The tab’s context menu offers the same action. Closing that window returns its tabs to the main editor. Tabs from all windows are restored in the main editor after restarting.
- **Group transforms.** In Select, drag around objects or use Shift-click or Command-click. Drag the selection to move it. Resize with the handles and hold Shift to preserve proportions. Use **Transform selection** to enter a size and rotation.
- **Open at login.** Enable this under **Settings → General**. macOS manages approval in **Login Items & Extensions**.

## Editing and window behaviour

- Edit text and process-block labels directly on the canvas. Enter adds a line, Command+Enter commits and Escape cancels. Auto-fit text adjusts a process label to its block as it changes size.
- Save complete named styles with separate colours, fills, stroke widths, font settings and effects for every tool. Apply, update, rename or delete a style, or edit its per-tool card. Blank or duplicate names are rejected. The selected style and current tool defaults persist.
- Layers uses a selectable object list with separate controls for ordering and deletion.
- Dialog height follows its content and is capped to the screen working area; long forms scroll.
- The monochrome macOS menu-bar icon restores the editor and starts captures. Closing the window hides it. Minimising keeps the app running in the Dock. Choose Quit from the icon or press Command+Q to exit completely. Clicking the Dock icon restores the hidden editor.

## Compact interface

The compact editor uses blue, graphite and light-grey palettes. The top bar holds the split capture button with delay, Open, Paste, tabs, Copy and Save. The primary annotation tools and the Image menu share a floating island at the top of the canvas viewport. The viewport uses the full space between the command bars. The bottom bar holds Undo and Redo on the left and Styles, Layers and zoom on the right. The options button opens a single setting directly or lists multiple settings. The canvas colour picker previews the background on the canvas while it is open. Style cards align the sliders and numeric fields across tools. Focus mode hides the tool island and command bars, and Escape restores them. macOS keeps its native window controls, file dialogs and keyboard conventions.

The build now opens the installed app and captures all three themes, plus a narrow-window layout, for visual review. Interface alignment does not imply full Windows feature parity; the preview limitations below still apply.

## Requirements and installation

- An **Apple Silicon Mac** (M1 or later), running **macOS 14 Sonoma or later**. Intel Macs are not supported.
- Open the `.dmg` and drag **Screenshots.app** to **Applications**, or extract the ZIP and move the app there. For an update in Finder, quit Screenshots first and choose **Replace** when copying it to Applications. Eject the disk image and open Screenshots from Applications. No separate .NET, Homebrew, OCR engine, account or server is required at runtime.
- The preview uses an **ad-hoc signature**. A downloaded copy may require first-launch approval. See [Apple’s guide to opening downloaded apps](https://support.apple.com/en-us/102445).
- On first capture, macOS may request permission under **System Settings → Privacy & Security → Screen & System Audio Recording** (called Screen Recording on some versions). Allow Screenshots if you want screen capture, then restart the app if macOS requests it. Opening and editing local images does not require capture permission.

## Available in this preview

- Native macOS region and window capture, capture of the display under the pointer or the main display, and a composite of all displays, with optional delay. Escape cancels interactive capture.
- Default **Control + Option + S / W / M / R** shortcuts for area, active window, display under the pointer and repeat capture. The capture menu and Help show the current bindings. To change one in Settings, select its field and press the new key combination. Delete disables that shortcut. Settings also shows whether each shortcut is global or available only in the editor. A shortcut keeps the editor visible so it can be captured. Button capture hides it until capture finishes or is cancelled.
- Open images, paste from the native clipboard, use separate tabs and create blank canvases. Open tabs are restored after restarting the app. Closing a tab does not ask for confirmation.
- Editable arrows, lines, shapes, pen strokes, highlights, text, numbered circles, pixelation, blur, magnification, spotlight and simple connected process blocks.
- Independent defaults for each tool, canvas background colours and transparency, colour palette and native macOS eyedropper.
- Undo/redo, duplicate, object movement, shape resizing, layer order, canvas resizing, crop and zoom around the mouse pointer.
- PNG and JPEG export, plus editable `.shot` projects using the Windows project schema. Font availability and rendering can differ between systems. Advanced transformed Windows objects are not guaranteed to match pixel-for-pixel in this first port.
- Blue, graphite and light grey themes. The interface and Help are available in English, Russian, Spanish, French and German. First launch follows the macOS preferred language with English as the fallback. A saved language choice takes priority.
- **Offline OCR** with bundled macOS ARM64 Tesseract 5.5.0 and the English, Russian, Spanish, French and German models. Recognise the selected region or the whole image. Models and the engine are packaged with the app, not downloaded at runtime.

Use the image menu or the canvas context menu to replace text. Select a region to recognise it offline, then edit the result and adjust its font, colours, outline and softness. The replacement stays editable, and the background is estimated from the region edges. Use Resize canvas from the same menu and drag an edge or corner to add space or trim it without scaling the image. Choose Transform screenshot to scale the screenshot layer itself, including past the edge of the canvas. Hold Shift to keep proportions when resizing the canvas or the screenshot.

## Editing shortcuts

| Shortcut | Action |
|---|---|
| Command + N | New blank canvas |
| Command + O | Open image or `.shot` |
| Command + V | Paste editable object, or image into the current canvas |
| Command + Shift + V | Paste image into a new tab |
| Command + C | Copy full image and keep the selected area or editable objects for pasting inside Screenshots |
| Command + S / Command + Shift + S | Save to the current path / choose a path and format |
| Command + Z / Command + Shift + Z | Undo / redo |
| Command + D | Duplicate selected object |
| Command + W / Command + Shift + T | Close / reopen a tab |
| Delete | Delete selected object |
| Escape | Clear selection |
| Command + mouse wheel | Zoom around the pointer |
| Shift + drag | Draw square or circle |
| Double-click text or process block | Edit on canvas |
| Command + Enter while editing | Finish text editing |
| Escape while editing | Cancel text editing |
| Command + Q | Quit completely |

Drag the visible handle on a shape to resize it. For arrows, drag an endpoint to resize or either bend handle to adjust the curve. New arrows start straight. Shape and text sliders preview changes on a selected object; Apply records a single edit. Screenshot transformation follows the visible image edges, including rotated layers with transparent padding. Hover over a process block in Select or Process Block to reveal its four connection points. Drag from a point to another block. Connections follow horizontal and vertical segments with rounded corners. Select a connection and drag an endpoint to reconnect it. With Step number, Arrow or Connector, drag from a numbered step to the canvas or another step. The arrow follows the attached steps when they move.

The checkerboard is an editor-only indication of transparency; it is not exported. JPEG uses a white background because JPEG cannot store transparency. Changing the canvas background does not remove opaque pixels already contained in an imported screenshot.

Preferences and restored tabs are stored in `~/Library/Application Support/Screenshots/`, not inside the application bundle. The app can therefore run from Applications without writing to a protected installation directory.

## Build on GitHub Actions

Push the `macos-arm64-preview` branch. The **macOS Apple Silicon preview** workflow runs on an ARM64 macOS runner and uploads a test artifact containing a `.dmg`, a `.zip`, checksums and the build audit. Open the completed Actions run and download **Screenshots-0.13.0-preview.9-macOS-arm64**.

The build requires network access for NuGet and the pinned OCR source companion already distributed with Windows 0.12.3. That is a build-time requirement. The finished app is intended to work offline.

If GitHub is reachable from your terminal but unavailable to the coding agent, run `python Mac/Packaging/run_ci.py` in the clean preview checkout. This helper pushes only `macos-arm64-preview`, follows the Actions run for that exact commit, downloads the successful artifact and verifies its checksums. Files are saved under `artifacts/macos-ci/<commit>/`. If the build fails, it saves the full GitHub run logs there instead. It uses the existing Git credential helper without writing or printing the credential, and it does not publish releases.

Add `--watch` to keep the helper open after a failed build. When a new fix is committed locally on the same preview branch, it pushes that commit and follows the next build automatically. It stops after downloading a successful DMG; Ctrl+C stops it earlier. Add `--keep-watching` with `--watch` to also stay open after a successful download while the interface screenshots are reviewed. The macOS project references the native macOS backend directly; the dependency audit rejects Windows, X11 and D-Bus backends.

The workflow builds the editor, compiles the AppKit bridge, builds the OCR engine from checksum-verified sources, verifies the five model checksums, strips Intel slices from native libraries, rejects Homebrew-linked dependencies, signs the test bundle and runs rendering/OCR checks. It then mounts the finished DMG and opens a temporary copy through Launch Services, as Finder does. The editor must open and render its main window, then exit cleanly. The startup check uses an isolated profile and saves a report and window image with the build artifacts. Packaging unregisters and removes its temporary app bundles after the checks. A failing check prevents test packages from being uploaded as successful builds.

For a local Apple Silicon build, install the .NET 10 SDK, Python 3.12+, CMake and Xcode Command Line Tools. Then run the same commands in `.github/workflows/macos-arm64-preview.yml`. The Windows WPF project is separate from this port.

## Update the local installation

When packaging locally, pass `--install` to update Screenshots after the build passes its checks. For an existing disk image, run the updater from the checkout:

```bash
python3 Mac/Packaging/install_app.py /path/to/Screenshots-macOS-arm64.dmg
```

The updater verifies the bundle, asks the installed app to quit so it can save its session, and swaps the contents of `/Applications/Screenshots.app` in place. It starts the app from that path. This workflow uses the same Python and Xcode tools as the local build.

## Real-Mac test checklist

Automated checks do not replace these interactive tests:

1. Start the app from Applications without administrator privileges or a separate .NET installation.
2. Test capture permission denied, allowed, and capture cancelled with Escape. Test region, repeat, active window and display capture. Move the pointer to another monitor and check both display commands.
3. Copy an image from Preview or a browser into Screenshots; copy with an area selected and confirm another app pastes the full image. Paste groups inside Screenshots and check that their connections stay editable.
4. Draw, move, resize and delete annotations; edit multiline text twice; type 110% and 400%, scroll to each edge and check a rotated screenshot with Shift.
5. Save PNG, JPEG and `.shot`, reopen the project, restart and verify tab restoration. Save a style, edit its per-tool card, update it and delete it; verify duplicate-name validation and restored selection. Exchange a `.shot` with Windows and check font differences.
6. Disconnect the network and recognise text in each of the five bundled OCR languages.
7. Check all three themes, all five interface languages, Retina scaling, a 600-point-wide window and the modal buttons. Drag and reset the island in each theme. Test close-to-menu-bar, minimise, Dock/menu-bar restore and explicit Quit.

Report the macOS version, the exact action, the expected result and a screenshot of any failure. The packaged build runs automated startup, editing and offline OCR checks on Apple Silicon. Use this checklist for manual testing on your Mac.

## If the app does not open

If Finder only reports that Screenshots cannot be opened, run these commands in Terminal and include the full output in the bug report:

```bash
sw_vers
"/Applications/Screenshots.app/Contents/MacOS/Screenshots" 2>&1
```

Direct launch can expose a native loader or runtime error hidden by Finder. Managed startup errors are also saved to `~/Library/Application Support/Screenshots/startup-error.log`. Include the exact Finder message and say whether you copied the app from the DMG or extracted a ZIP. A successful CI startup does not validate Gatekeeper approval for a quarantined download on another Mac.

If `spctl --assess --type execute --verbose=4 /Applications/Screenshots.app` reports `File created by an AppSandbox, exec/open not allowed`, the downloaded copy has a hard-quarantine restriction. Apple documents this as [errSecCSFileHardQuarantined](https://developer.apple.com/documentation/security/errseccsfilehardquarantined). The application has not started at that point.

For a trusted development preview built from this repository, you can first verify its code signature and then remove the quarantine attribute from this installed app only:

```bash
/usr/bin/codesign --verify --deep --strict "/Applications/Screenshots.app" &&
/usr/bin/xattr -dr com.apple.quarantine "/Applications/Screenshots.app" &&
/usr/bin/open "/Applications/Screenshots.app"
```

This is a manual step for testing a trusted preview. A release intended to pass standard Gatekeeper checks should use a Developer ID signature and Apple notarization. A download tool can also apply an execution-blocking quarantine flag to a properly signed app; downloading the original DMG directly through Safari is a useful way to distinguish that transfer problem. Report the download method and the exact command output if opening still fails.

## Licenses

Screenshots is MIT licensed, copyright Pavel Shpagin. The app includes third-party license texts and package metadata under `Screenshots.app/Contents/Resources/licenses/`, with its own MIT license alongside them. OCR uses Tesseract (Apache-2.0), Leptonica (BSD-2-Clause), libpng and zlib; the bundled traineddata models use Apache-2.0. Avalonia, SkiaSharp and the .NET runtime add their own license notices. Windows-specific Microsoft C runtime notices are not copied into the macOS OCR package. See the generated license folder for the actual shipped components.
