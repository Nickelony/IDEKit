# Extraction candidates

This file lists code in the applications that use the library, chiefly Tomb Editor, that could move into the
library as a generic package or as a feature of an existing one, and commits to none of it. A candidate moves to
[BACKLOG.md](BACKLOG.md), with an id, when the owner decides to extract it; a candidate set aside keeps a line
with the reason, so the question is not asked again.

Each candidate names its source in the host's repository, the package it would join, and a `Value` score and a
size on the scale that BACKLOG.md defines. The paths are accurate when written and drift with the host, so read
the host's code before starting one. A candidate whose extraction would change a published member says so,
because it then lands before publication or waits for a major version.

## Leaning yes

### A neutral image file package around RasterImage
Value 55 · M · `Nickelony.Toolkit.ImageFiles` (a new package)

Source: `Nickelony.Toolkit.NativeIcons` (`RasterImage`, `PngCodec` and the internal PNG and DIB code),
`TombIDE/TombIDE.Core/Game/ImageDecoder.cs`, `PcxDecoder.cs` and `TgaDecoder.cs`,
`TombLib/TombLib/Utils/ImageC.cs` (`FromStream`, `IsTga` and `SaveToFile`).

A package with no package reference would read and write image files as a `RasterImage`, in managed code on
every platform. It takes `RasterImage`, its `Resize` and `PngCodec` out of NativeIcons unchanged, turns the
internal DIB decoder and writer into a public BMP codec, and adds readers for TGA and PCX. Each decoder reads the
header first and refuses an image above a pixel bound before it allocates, as `PngCodec.Decode` does. A detector
names the format from the first bytes and tests TGA last, because TGA has no signature; both hosts write that
test today.

| Format | Read | Write | Comes from |
| --- | --- | --- | --- |
| PNG | Every color type and depth, the palette, `tRNS` and Adam7 | 8-bit RGB for an opaque image, RGBA otherwise | NativeIcons |
| BMP, and a DIB with no file header | 1 to 32 bits with bit fields; RLE4, RLE8 and the 12-byte OS/2 header are new, because no icon holds them | 24-bit for an opaque image, 32-bit otherwise | The internal DIB code of NativeIcons |
| TGA | Image types 1, 2, 3, 9, 10 and 11 at 8 to 32 bits, every origin, and the version 2 footer | None | New; TombIDE wraps Pfim today |
| PCX | 8-bit with the palette at the end, and 24-bit in three planes, run-length coded | None | TombIDE's `PcxDecoder` |
| PSD, flattened | A later stage: [Read layered image documents as one flattened image](IDEAS.md#read-layered-image-documents-as-one-flattened-image) | None | bzPSD in TombLib today |

JPEG and WEBP stay out. Their decoders are large, they parse untrusted files where a defect is a security bug,
and SkiaSharp decodes both, which an Avalonia host carries already as its renderer. GIF, and the WMF and EMF
metafiles that `ImageC` reads through System.Drawing, stay out until a host asks. DDS stays out too: its pixels
are the block-compressed formats of a GPU, and Pfim, which reads DDS in TombLib today, is managed and runs on
every platform, so DDS does not hold Tomb Editor to Windows. TombLib keeps Pfim for DDS alone.

NativeIcons keeps the ICO and ICNS codecs, `IconImage`, `IconImageSet`, the executable, bundle and theme writers,
and the host lookup. It references the new package, because `IconImage.FromPng`, `IconImage.FromBitmap` and
`IconImage.Decode` name `RasterImage`, so a host of NativeIcons gets it too. An icon bitmap stores its color rows
and an AND mask under one doubled height; NativeIcons keeps that rule and hands the color rows to the public DIB
entry. That entry has to be public, because an `InternalsVisibleTo` grant names only a test assembly, and it has
a second use: the Windows clipboard format `CF_DIB` holds the same bitmap with no file header.

The split of the icon formats, set aside below, named its package `IconFormats` and kept it narrow because the
PNG code served icons. With PNG and BMP in a package of their own, ICO and ICNS are what that split would move.
`ImageFiles` pairs with `Nickelony.Toolkit.TextFiles` and names the scope: files in and out, and no image
processing, which a name such as `Imaging` would invite.

The entry departs from the stance, stated in the set-aside note on `ImageQuantizer`, that the library plans no
imaging package, and draws the line at codecs instead. Two hosts ask for codecs: TombIDE Core writes TGA and PCX
decoders of its own and calls SkiaSharp for BMP, and Tomb Editor loads its textures through System.Drawing, which
runs on Windows only and so blocks an Avalonia port of Tomb Editor. Image processing still has no host that needs
it from the library, so the quantizer, the filters of `ImageC` and any resampler besides `RasterImage.Resize` stay
out.

The hosts gain unequally:

- **TombIDE Core gains little.** Its PCX reader and TGA wrapper move out, Pfim leaves Core, the BMP read leaves
  SkiaSharp with the header check that tells a 32-bit bitmap with alpha, and the 24-bit bitmap writer of
  `ImageEncoder` becomes a call. SkiaSharp stays for JPEG and WEBP.
- **TombLib's `ImageC` gains most.** PNG, BMP and TGA, and PSD at the later stage, decode with no System.Drawing,
  and PNG and BMP save with none. JPEG, GIF and the metafiles are what remain, and an Avalonia port reads JPEG and
  GIF through its SkiaSharp. `ImageC` holds BGRA and `RasterImage` holds RGBA, so each load and save swaps two
  channels.
- **A sample host gains a preview.** A sample that previews an image file from its explorer would give each
  public codec the consumer that rule C11 of [CONVENTIONS.md](CONVENTIONS.md) asks for; until one does, TombIDE
  is the adopter row.

The faster profile for the PNG writer, below, joins this package. It adds an option to `PngCodec.Encode`, which
is additive and so may follow publication. Its BGRA swizzle is what keeps the saves of `ImageC` fast, because
`ImageC` holds BGRA; a BGRA entry of the writer would spare it the swap.

The move of `RasterImage` and `PngCodec` to another package and namespace breaks a compiled host, so it lands
before publication or waits for a major version. A type forward cannot soften it, because the type would keep
the `NativeIcons` namespace. The TGA and PCX readers are new surface and could follow in a minor release; the
move, the BMP codec and its DIB entry come first, because NativeIcons depends on their shape.

The risks are what a codec package invites:

- **Scope creep.** A format joins only when a host asks and its reader is small. Filters, drawing, color
  management, animation and metadata stay out, and the readme says so.
- **Parsers of untrusted files.** A texture or a downloaded level is untrusted input. Each decoder checks every
  length against the bytes left and fails with `InvalidDataException`, and each format gets the truncated and
  malformed cases that `MalformedImageTests` holds for PNG and ICO. The repository has no fuzzing harness, so a
  coverage-guided run over each decoder is new tooling.
- **The size bound.** `RasterImage.MaxSize` is 8192 pixels per side, which suits icons, while TombIDE accepts a
  square of 16384. Textures want the side bound raised and the pixel bound of each decode call to do the
  limiting, and the value is public, so it is settled before publication.
- **Parity with Pfim.** A TGA file that Tomb Editor loads through Pfim today must load the same, so the TGA files
  of the games are the test corpus.

### A faster profile for the PNG writer
Value 35 · S · `Nickelony.Toolkit.ImageFiles`, or `Nickelony.Toolkit.NativeIcons` until the image file package
lands

Source: `TombLib/TombLib/Utils/PngWriter.cs`.

The writer of `Nickelony.Toolkit.NativeIcons` tries all five PNG row filters on every row, keeps the smallest,
and compresses at `CompressionLevel.Optimal`, which gives small files slowly. Tomb Editor's writer uses the Sub
filter alone, `CompressionLevel.Fastest`, and an AVX2 or SSSE3 swizzle from BGRA to RGBA, which is fast and
writes larger files. Neither is better in general: an icon written once wants the small file, and a texture
written on every save wants the speed. A speed option of the writer would select the filter strategy and the
compression level, and the filters would run on `Vector128` so every processor architecture gains, instead of
the x86 intrinsics. The swizzle matters only to a caller that holds BGRA pixels.

## Strong candidates

### A native viewport host for WPF
Value 62 · M · `Nickelony.Toolkit.NativeHost.Wpf` (a new package)

Source: `TombLib/TombLib.WPF/Controls/Rendering/RenderingPanel*.cs`, `TombLib/TombLib.WPF/Input/*`.

An `HwndHost` that turns the window messages of an embedded native surface into pointer and key events, with
capture, focus, mouse-leave tracking and the cursor, registers an OLE drop target on the native window, coalesces
redraws, reports its size in device pixels, and hides the surface behind an error overlay when rendering fails.
A WPF host that embeds Direct3D, Vulkan, OpenGL or Skia loses WPF input over the native window and rebuilds this.
The renderer types, the editor key type, the localizer and the logger come out behind a surface contract. The
floating toolbox of CONTROLS-2 builds on it.

### Marquee selection, grid navigation and lazy thumbnails for a tile list
Value 50 · M · a new WPF package or `Nickelony.Toolkit.TreeList`

Source: `TombEditor/Features/DockableViews/ContentBrowser/ContentBrowserView.xaml.cs`,
`TombEditor/Features/Dialogs/EventSetEditor/RubberBandSelection.cs`.

A list of tiles in a wrap panel gains marquee selection that caches the item bounds when the drag starts and
commits the selection at once, a press on a selected item that keeps the multi-selection for a drag, arrow keys
that move by the column count, tile zoom on Ctrl and the wheel, and a queue that loads the thumbnails of the
visible items only. Tomb Editor builds marquee selection in several of its views, so attached behaviors over a
small selectable contract would serve all of them.

### A settings dialog over the settings store
Value 45 · M · `Nickelony.Toolkit.Settings.Wpf` (a new package)

Source: `TombEditor/Features/Dialogs/Options/OptionsWindowViewModel.cs` and its templates.

Tabs of groups of options of the kinds bool, number, text, choice and color, chosen by a template selector, with a
search that hides the options, then the groups, then the tabs that do not match, a reset of a page to its
defaults, and Apply, OK and Cancel. `Nickelony.Toolkit.Settings` stores the values and shows nothing. The editors
would come from CONTROLS-1 and `Nickelony.Toolkit.ColorPicker`, and the schema would replace the reflection over
property names that Tomb Editor uses.

### A cancellable operation dialog with a log
Value 40 · M · `Nickelony.Toolkit.Operations` with a WPF half

Source: `TombEditor/Features/Dialogs/Operation/*`.

A dialog that runs work with a progress value, a colored log that copies its lines, a cancel that the work
observes, a close that requests the cancel instead of leaving the work running, and a failure path that tells a
cancellation from an error, and that mirrors its progress on the owner's taskbar button because the dialog has
none of its own. It is the WPF face of the operation tracker, and `TaskbarProgressSynchronizer` mirrors that tracker onto the owner's taskbar button.

### Custom window chrome and its WPF workarounds
Value 40 · S · `Nickelony.Toolkit.Windowing.Wpf` and `Nickelony.Toolkit.Theming.Wpf`

Source: `DarkUI/DarkUI.WPF/Styles/Window.xaml`, `Window.xaml.cs`, `DarkUI/DarkUI.WPF/Extensions/WindowFrameExtensions.cs`.

A `WindowChrome` style with a custom title bar, the Windows 11 border color through `DwmSetWindowAttribute`
with guards for older systems, a fix for the extra frame size that `WindowChrome` with `SizeToContent` adds
(dotnet/wpf#8419), and a repaint after a splitter drag over hosted native windows. The helpers fit the windowing
package and the style fits the theming package.

## Later

### A timeline viewport shared by Tomb Editor's timelines
Value 30 · M · `Nickelony.Toolkit.Timeline` (a new package)

Source: `TombEditor/Features/FlybyTimeline/UI/FlybyTimelineControl*.cs`,
`TombLib/TombLib.WPF/CustomControls/AnimationTrackBar.cs`.

Most of the flyby timeline serves the Catmull-Rom camera sequence: the speed curve, the camera cuts, the
freezes and the ruler time that skips the cut regions. The part a sequencer, an animation editor or an audio
editor would share is small: the mapping of time to pixels, the zoom around the pointer with clamped bounds,
the tick spacing that adapts to the zoom, scrubbing, and a marker drag past a threshold. The animation track
bar of WadTool draws a second timeline with the same needs, so an engine-free viewport model with tests could
serve both before it serves a host outside Tomb Editor. A full timeline control waits for such a host.

### A vector icon registry for WPF
Value 45 · S · `Nickelony.Toolkit.Icons.Wpf` (a new package)

Source: `TombLib/TombLib.Icons/*`.

Embedded SVG files load into frozen `DrawingImage` values through a cache, sized from their `viewBox`, with a
path check on the icon id, a color inversion for light themes and an `{Icon}` markup extension. It needs
SharpVectors, which no package of the library takes today, so it waits until that dependency is decided.

### A cubic Bézier easing editor
Value 28 · S · a new WPF package

Source: `WadTool/Controls/BezierCurveEditor.cs`, `TombLib/TombLib/Types/BezierCurve2.cs`.

A two-handle editor for an easing curve with presets, evaluation by De Casteljau and the y of an x by
Newton-Raphson. It suits animation settings and waits for a host other than WadTool.

### A recent-files list and menu
Value 28 · S · `Nickelony.Toolkit.WorkspaceState`

Source: `TombEditor/EditorActions.cs`, `SoundTool/ViewModels/MainViewModel.cs`, WadTool.

A capped list that moves a reopened file to the front, and a menu that skips the open and the missing files,
escapes the access-key underscore, and clears. Tomb Editor's tools each build one. Whether the recent store of
`Nickelony.Toolkit.Settings.QuickPick` and `Nickelony.Toolkit.WorkspaceState` covers it needs checking first.

### Application startup for a WPF tool
Value 30 · S · a small `Nickelony.Toolkit.AppHost.Wpf`

Source: `TombLib/TombLib/Utils/Logging.cs` and the `Program.cs` of TombEditor, WadTool and SoundTool.

Per-monitor DPI awareness, the code-page encoding provider, the single-instance check, a dispatcher exception
handler that asks whether to continue, logging targets with a startup banner, and an exit that ends native
threads. Each part is small and some exist already (`Nickelony.Toolkit.SingleInstance`, the error tracker of
`Nickelony.Toolkit.AsyncCoordination`).

### 3D picking, cameras and mesh interchange
Value 25 · L · `Nickelony.Toolkit.Geometry` (a new package)

Source: `TombLib/TombLib/Utils/Collision.cs`, `TombLib/TombLib/Graphics/*Camera.cs`, `TombLib/TombLib/GeometryIO/*`.

Ray, triangle, box, sphere and plane tests on `System.Numerics` (a port that keeps its MIT headers), orbit and
free cameras, a frustum, and importers and exporters for OBJ, Metasequoia and the formats of Assimp. It matters
only if the library serves 3D tools.

## Set aside

- **The dependency audit tool** (`Tools/DependencyAudit/Program.cs`) proves that a program never reaches a
  forbidden assembly. The library already refuses a UI-framework package in a neutral project at build time
  (`Directory.Build.targets`) and checks packed dependencies in `PackedDependencyGuardTests`, so it adds a check
  of the built output that no rule here needs.
- **`RectPacker` and `RectPackerTree`** pack rectangles into a texture atlas, which only an atlas tool needs.
- **`ImageQuantizer`** reduces an image to a palette, which is image processing, and the library plans none; the
  image file package under Leaning yes holds codecs only.
- **A split of the icon formats out of NativeIcons** (`IconFormats`) would move ICO and ICNS alone once the image
  file package takes `RasterImage`, PNG and BMP, and no host reads those two formats without the icon writers.
- **`CatmullRomSpline`** and the other curve math serve the level geometry.
- **`Cache<K,V>`** overlaps `MemoryCache`.
- **`Levenshtein`** in TombLib and DarkUI.WPF is replaced by `Nickelony.Toolkit.FuzzyMatching`.
- **The dialog service of TombLib.WPF** is a common MVVM pattern that many libraries offer.
- **`AlternatingTreeView`** colors alternate rows, which a style of the tree list covers.
- **`BrowseFolderDialog`** wraps `IFileOpenDialog`, which the `OpenFolderDialog` of .NET 8 replaces.
- **The chunk reader and writer** of TombLib store a file format and serve no host concern.
- **`Hash`**, a BLAKE3 value with SIMD equality, needs the Blake3 package for a narrow use.
- **The WinForms DarkUI** themes WinForms controls, which the library does not target.
- **The node editors, the 2D map and grid panels and the Lua property grid** are bound to triggers, rooms and
  script values; only their zoom at the cursor and their link geometry are generic, and both are small.
