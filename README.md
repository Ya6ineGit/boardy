# Boardy Studio — Realistic Windows 11 Desktop Whiteboard
<img width="1359" height="836" alt="image" src="https://github.com/user-attachments/assets/297679d2-e175-4175-ad99-252390fd86dd" />

**Boardy Studio** is a native Windows 11 desktop whiteboard application built with **C# / .NET 10 / WPF** and Win32 DWM integration. It has **zero external NuGet dependencies** and runs hardware-accelerated directly on Windows 11.

## Key Features

### 1. Custom Windows 11 Window Chrome
- Completely custom frameless title bar with rounded corners, soft DWM shadow, and custom Minimize / Maximize-Restore / Close buttons.
- All-edge & corner window resizing (`WM_NCHITTEST`), double-click title bar maximize/restore, and native **Windows 11 Snap Layouts** support on hover over Maximize (`HTMAXBUTTON`).
- Smooth opening animation, **Always-on-Top** toggle, **Frameless Mode**, **Fullscreen Mode (`F11`)**, adjustable **Window Opacity**, and **Click-Through Overlay Mode** (toggle back anytime with **`Ctrl + Alt + B`**).

### 2. Realistic Physical Whiteboard Appearance (11 Styles)
- **Classic Glossy Whiteboard**, **Matte Ceramic**, **Dark Blackboard**, **Green Chalkboard**, **Tempered Glass**, **Natural Corkboard**, **Grid Whiteboard**, **Dotted Studio**, **Engineering Blueprint**, **Transparent Glass**, and **Custom Image**.
- Procedural tileable surface textures (enamel, matte grain, chalk slate smudges, speckled cork, blueprint fibers).
- Physical frame materials: Brushed Aluminum, Warm Oak, Dark Walnut, Matte Black Metal, Frosted Glass, Slim Minimal, or None.
- Adjustable texture intensity, lighting/gloss reflection, surface brightness, frame thickness, corner radius, grid spacing, corner screw details, and optional **physical marker tray** with dry-erase markers/chalk and a felt eraser.

### 3. Drawing, Shapes, Smart Recognition & Fill
- **11 freehand tools**: Pen, Fine-Tip Pen, Thick Marker, Highlighter, Graphite Pencil, Brush (pressure-sensitive), Chalk (dust speckles), Neon Glow Pen, Calligraphy Nib, Eraser, and Stroke Eraser.
- **Full HSV/RGB/HEX color picker** with alpha channel, 5 preset palettes, saved & recent colors, gradient mode, and **Eyedropper** sampling from the live board.
- **16 geometric shapes**: Line, Arrow, Double Arrow, Rectangle, Rounded Rectangle, Circle, Ellipse, Triangle, Polygon, Star, Diamond, Speech Bubble, Cloud, Left/Right Brackets, and Freeform.
- **Smart Shape Recognition**: Roughly draw a line, arrow, circle, ellipse, triangle, rectangle, diamond, or polygon and accept/reject the suggested conversion.
- **Shape & Diagram Generator**: Generate editable Flowcharts, Mind Maps, Tables, Grids, Coordinate Graphs, Regular Polygons, Process Diagrams, and Repeating Patterns.
- **Flood Fill Bucket & Replace Color** with adjustable tolerance, solid, gradient, hatch, cross-hatch, dot, and transparent fills.

### 4. Text, Unicode/RTL & Sticky Notes
- Editable text boxes and sticky notes with inline double-click editing.
- Font selection, Bold, Italic, Underline, Highlight, Bulleted/Numbered lists, sticky note colors, and **full Arabic / Unicode Right-to-Left (RTL)** support.

### 5. Multimedia Support
- **Images**: PNG, JPG/JPEG, BMP, WEBP, and offline **SVG** rendering.
- **Animated GIFs**: Decoded with per-frame timing delays and disposal modes; keeps animating smoothly while other board objects are edited.
- **Videos**: Embedded Windows Media playback (`MP4`, `MOV`, `AVI`, `MKV`, `WMV` depending on installed Windows codecs) with play/pause, timeline scrubber, volume, mute, loop, and full-screen playback.
- Drag & drop files directly from Windows Explorer onto the board.

### 6. Object Manipulation, Layers, Infinite Canvas & Accessories
- Single & multi-select marquee, move, 8-point resize handles, rotation handle (Shift snaps 15°), group/ungroup, lock/unlock, flip H/V, drop shadows, align left/center/right/top/bottom, bring to front/send to back, snap-to-grid, and smart alignment guides.
- Layer management (add, hide/show, lock/unlock).
- Infinite canvas with **Space + Drag** / middle-mouse pan, cursor-centered mouse wheel zoom, zoom-to-fit (`Ctrl+0`), reset zoom (`Ctrl+1`), **live interactive Minimap**, and multiple board pages/tabs.
- **Physical board accessories**: Magnets (Red/Blue/Gold), Pushpins (Red/Yellow/Green), Masking Tape, Ruled Paper Sheets, Corner Clips, Mini Labels, Physical Eraser Prop, and Marker Pen Prop.

### 7. Native Saving, Recovery & Export
- Native **`.boardy`** ZIP project archive preserving pages, layers, strokes, shapes, text, accessories, embedded media assets, theme appearance, and viewport.
- Atomic crash-resistant saves + automatic session recovery (`%AppData%\Boardy\AutoSave\recovery.boardy`).
- Export to **PNG**, **JPG**, **PDF** (standalone pure C# PDF writer), and **SVG**.

## Keyboard Shortcuts
| Shortcut | Action |
|---|---|
| `Ctrl + Z` / `Ctrl + Y` | Undo / Redo |
| `Ctrl + C` / `X` / `V` | Copy / Cut / Paste |
| `Ctrl + A` / `Ctrl + D` | Select All / Duplicate |
| `Ctrl + G` / `Ctrl + Shift + G` | Group / Ungroup |
| `Delete` | Delete Selection |
| `Ctrl + S` / `Ctrl + Shift + S` | Save / Save As |
| `Ctrl + O` / `Ctrl + N` | Open / New Board |
| `Space + Drag` | Pan Canvas |
| `Mouse Wheel` | Zoom at Cursor |
| `Ctrl + 0` / `Ctrl + 1` | Zoom to Fit / Reset 100% |
| `F10` / `Ctrl + Shift + H` | Toggle Board-Only Mode (hide all UI & window bar) |
| `F11` | Toggle Fullscreen |
| `Ctrl + Alt + B` | Toggle Click-Through Overlay Mode |
| `V` / `P` / `E` / `T` / `S` | Select / Pen / Eraser / Text / Shape |
| `Escape` | Cancel Operation / Exit Fullscreen |

## Build & Run Instructions

### Prerequisites
- Windows 10/11 (x64)
- [.NET 10 SDK](https://dotnet.microsoft.com/download) (or open `Boardy.sln` in Visual Studio 2022/2025+)

### Build from CLI
```powershell
dotnet build Boardy.sln -c Release
```
Run the built executable directly:
```powershell
.\src\Boardy\bin\Release\net10.0-windows\Boardy.exe
```

### Create a Portable Distribution
```powershell
dotnet publish src\Boardy\Boardy.csproj -c Release -r win-x64 --no-self-contained -o publish\Boardy
```
*(Use `--self-contained true -p:PublishSingleFile=true` for a single-file bundle when online with NuGet access.)*

## Project Structure
```text
d:\boardy\
├── Boardy.sln
├── README.md
└── src\Boardy\
    ├── App.xaml / App.xaml.cs
    ├── app.manifest
    ├── Assets\               # boardy.ico & logo.png
    ├── Controls\             # BoardCanvas, RealisticBoardFrame, MinimapControl, ColorPickerControl, VideoBoardControl
    ├── Helpers\              # GeometryHelpers
    ├── Models\               # BoardDocument, BoardElements, BoardTheme, ToolSettings, AppSettings
    ├── Native\               # Win32Interop (DWM, Snap Layouts, Click-Through, Hotkeys)
    ├── Services\             # BoardTextureGenerator, ShapeRecognitionService, ShapeGeneratorService, FloodFillService, GifDecoderService, SvgLoaderService, ProjectFileService, ExportService, UndoRedoService, SettingsService
    ├── Themes\               # StudioTheme.xaml
    ├── ViewModels\           # ObservableObject & RelayCommand
    └── Views\                # MainWindow, ThemeGalleryDialog, ShapeGeneratorDialog, SettingsDialog, FullscreenVideoWindow
```

## Notes / Known Scope Limits
- Video playback uses WPF `MediaElement` (Windows Media Foundation), so formats such as `MKV` or `MOV` depend on codecs installed on the user's Windows 11 system.
- SVG import supports common vector primitives (`path`, `rect`, `circle`, `ellipse`, `line`, `polyline`, `polygon`, `g`, inline styles). Complex SVG filters/gradients/masks are simplified.
- PDF export embeds a high-resolution (2x DPI) raster snapshot of the current board view into a valid PDF 1.4 document.
- Portable executable depends on the installed .NET 10 Windows Desktop Runtime (already present on this machine).
