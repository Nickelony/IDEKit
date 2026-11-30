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

### Image file formats as a group of packages around RasterImage
Value 60 · XL · the `Nickelony.Toolkit.Imaging` group (new packages in `src/Toolkit/Imaging/`)

Source: `Nickelony.Toolkit.NativeIcons` (`RasterImage`, `PngCodec` and the internal PNG and DIB code),
`TombIDE/TombIDE.Core/Game/ImageDecoder.cs`, `ImageEncoder.cs`, `PcxDecoder.cs` and `TgaDecoder.cs`,
`TombLib/TombLib/Utils/ImageC.cs` (`FromStream`, `IsTga` and `SaveToFile`).

A group of small packages would read and write image files as a `RasterImage`, in managed code on every
platform, with no package reference outside the group. A host takes the core and the formats it needs, and no
package bundles them all. Each format package references the core alone and keeps one flat namespace, as every
`Toolkit` package does. Each decoder reads the header first and refuses an image above a pixel bound before it
allocates, as `PngCodec.Decode` does.

| Package | Holds | Estimated lines |
| --- | --- | --- |
| `Nickelony.Toolkit.Imaging` | `RasterImage` and its `Resize`, moved from NativeIcons; the default pixel bound; the codec and reader contracts with their header test; the helper that tries the host's list of codecs; the palette and pixel conversions that several formats share | 450, of which 270 move |
| `Nickelony.Toolkit.Imaging.Png` | `PngCodec`, moved unchanged, with a public read of the size that the ICO and ICNS code of NativeIcons calls | 800, of which 770 move |
| `Nickelony.Toolkit.Imaging.Bmp` | `BmpCodec` over the internal DIB code, which gains the file header, RLE4, RLE8 and the 12-byte OS/2 header, and a public DIB entry with no file header; writes 24-bit for an opaque image and 32-bit otherwise | 550, of which 280 move |
| `Nickelony.Toolkit.Imaging.Tga` | `TgaCodec`: image types 1, 2, 3, 9, 10 and 11 at 8 to 32 bits, every origin and the version 2 footer; writes uncompressed and run-length coded files | 350 |
| `Nickelony.Toolkit.Imaging.Pcx` | `PcxCodec`: 8-bit with the palette at the end and 24-bit in three planes, run-length coded, both read and written | 250 |
| `Nickelony.Toolkit.Imaging.Psd` | `PsdReader`: the flattened image of a PSD or PSB file, raw or PackBits, RGB, grayscale and CMYK at 8, 16 and 32 bits, with CMYK converted without a color profile | 450 |

The estimates count product code without tests, about 2,850 lines in all, of which about 1,300 move from
NativeIcons; the tests add about as much again.

A format is of one of two kinds, and the kind decides what its package does:

- A raster format holds one image, so its package reads and writes it through a codec: `PngCodec.Decode` and
  `PngCodec.Encode`, and the same pair for BMP, TGA and PCX.
- A document format holds layers, so its package reads only the flattened image, through a reader:
  `PsdReader.Read`. It never writes, because a flat PSD would be a lossy export dressed as the real format.

Photoshop writes the flattened copy only while Maximize Compatibility is on, and its version info resource (1057)
says whether the copy is real. For a file with no real copy, `PsdReader.Read` returns an outcome that says so and
tells the user to save the file again with Maximize Compatibility on; it never blends the layers itself. PSD is
in the first stage because TombLib reads it through bzPSD, a System.Drawing decoder, which an Avalonia Tomb
Editor cannot take.

Detection belongs to the formats, because the core cannot know a format whose package the host did not
reference. Each codec and reader has its own test, such as `CanRead(ReadOnlySpan<byte> data)`, which takes the
content of the file or its start and states the fewest bytes it needs. The TGA test checks the version 2 footer
only when it gets the whole file, because the footer ends the file, and the header otherwise. The host lists the
codecs it uses, and a small helper of the core tries them in the order given. TGA goes last, because it has no
signature. Nothing registers globally: there is no static registry and no assembly scan.

For example, Tomb Editor would list PNG, BMP, PSD and TGA, with Pfim for DDS and System.Drawing or SkiaSharp
for JPEG outside the group, and TombIDE Core would list PNG, BMP, PCX and TGA, with SkiaSharp for JPEG and
WEBP outside it.

Shared code is either public in the core or copied, because an `InternalsVisibleTo` grant names only a test
assembly. The core holds the few public pieces that several formats need: the expansion of a palette to pixels,
and the pixel conversions between BGRA and RGBA and from 24 to 32 bits. Each format keeps its own run-length
coding, because the variants differ: TGA packets, PCX runs, PSD PackBits and the RLE4 and RLE8 of BMP. That keeps
the public API of the core small.

JPEG and WEBP stay out for reading and writing alike, so no package is partly done. Their decoders are large,
they parse untrusted files where a defect is a security bug, and SkiaSharp reads and writes both, which an
Avalonia host carries already as its renderer. GIF, and the WMF and EMF metafiles that `ImageC` reads through
System.Drawing, stay out until a host asks. DDS stays out too: its pixels are the block-compressed formats of a
GPU, and Pfim, which reads DDS in TombLib today, is managed and runs on every platform.

The packages form a group inside `Toolkit`, as the command runner, the key bindings and the quick pick do, and
not a kit of their own. `Toolkit` is already a family of packages that a host takes one at a time, and a kit of
its own would cost a repository, a CI pipeline and a release line with no gain today. The scope rule keeps the
`Imaging` name from drifting toward a general imaging library: the group holds file formats only. ImageMagick is
the shape it avoids, because a host cannot take one format of it without the whole library.

The core takes the bare name `Nickelony.Toolkit.Imaging` and each format a suffix, as every group of `Toolkit`
names its core, such as `Nickelony.Toolkit.QuickPick` beside `Nickelony.Toolkit.QuickPick.Files`. No package
bundles the formats. If one is ever made, its name is `Nickelony.Toolkit.Imaging.All`, after the NuGet
metapackage `Microsoft.AspNetCore.All`, which ASP.NET Core 3.0 dropped, in part because every host that took it
pulled in every package; that cost is why the group has none. `Nickelony.Imaging` is no option, because it would
read as a family beside `Toolkit`, `CodeKit` and `Lsp`.

The entry departs from the stance, stated in the set-aside note on `ImageQuantizer`, that the library plans no
imaging package, and draws the line at file formats instead. Two hosts ask for them: TombIDE Core writes TGA and
PCX decoders of its own and calls SkiaSharp for BMP, and Tomb Editor loads its textures through System.Drawing,
which runs on Windows only and so blocks an Avalonia port of Tomb Editor. Image processing still has no host that
needs it from the library, so filters, drawing, color management, the quantizer and any resampler besides
`RasterImage.Resize` stay out.

NativeIcons keeps the ICO and ICNS codecs, `IconImage`, `IconImageSet`, the executable, bundle and theme writers,
and the host lookup. It references `.Png` and `.Bmp`, because `IconImage` names `RasterImage` and reads PNG
sizes and bitmaps. An icon bitmap stores its color rows and an AND mask under one doubled height; NativeIcons
keeps that rule, hands the color rows to the DIB entry and appends the mask when it writes. The DIB entry has to
be public, because an `InternalsVisibleTo` grant names only a test assembly, and it has a second use: the Windows
clipboard format `CF_DIB` holds the same bitmap with no file header.

The split of the icon formats, set aside below, named its package `IconFormats` and kept it narrow because the
PNG code served icons. With PNG and BMP in packages of their own, ICO and ICNS are all that split would move.

The hosts gain unequally:

- **TombIDE Core gains little.** Its PCX reader and TGA wrapper move out, Pfim leaves Core, the BMP read leaves
  SkiaSharp with the header check that tells a 32-bit bitmap with alpha, and the 24-bit bitmap writer of
  `ImageEncoder` becomes a call. SkiaSharp stays for JPEG and WEBP.
- **TombLib's `ImageC` gains most.** PNG, BMP, TGA and PSD load with no System.Drawing, and PNG, BMP and TGA save
  with none, so bzPSD leaves and Pfim stays for DDS alone. JPEG, GIF and the metafiles are what remain, and an
  Avalonia port reads JPEG and GIF through its SkiaSharp. `ImageC` holds BGRA and `RasterImage` holds RGBA, so
  each load and save swaps two channels.
- **A sample host gains a preview.** A sample that previews an image file from its explorer would give each
  public codec the consumer that rule C11 of [CONVENTIONS.md](CONVENTIONS.md) asks for; until one does, TombIDE
  and Tomb Editor are the adopter rows.

The faster profile for the PNG writer, below, joins `.Png`. It adds an option to `PngCodec.Encode`, which is
additive and so may follow publication. Its BGRA swizzle is what keeps the saves of `ImageC` fast, because
`ImageC` holds BGRA; a BGRA entry of the writer would spare it the swap.

The move of `RasterImage` and `PngCodec` to other packages and namespaces breaks a compiled host, so the core,
`.Png` and `.Bmp` land before publication or wait for a major version, and the contracts of the core settle with
them. A type forward cannot soften the move, because the type would keep the `NativeIcons` namespace. `.Tga`,
`.Pcx` and `.Psd` are new packages and could follow in a minor release, but landing them with the move lets each
host migrate once. The work takes two lanes: the core with PNG and BMP, then TGA, PCX and PSD.

The risks are what a group of format packages invites:

- **Scope creep.** A format joins only when a host asks and its package stays small, and it joins as a codec or
  as a reader by its kind. Filters, drawing, color management, animation and metadata stay out, and the readme
  of the core says so.
- **Parsers of untrusted files.** A texture or a downloaded level is untrusted input. Each decoder checks every
  length against the bytes left and fails with `InvalidDataException`, and each format gets the truncated and
  malformed cases that `MalformedImageTests` holds for PNG and ICO. The repository has no fuzzing harness, so a
  coverage-guided run over each decoder is new tooling.
- **The cost of the split.** Each of the six packages carries the overhead that every package of the library
  carries already: a project file, a public API baseline, a readme, a test project and the consumer that rule C11
  asks for. The group ships at the one version that every package of the library shares, so the split adds no
  release line. Its cost at run time is negligible, because .NET loads an assembly on first use only.
- **The size bound.** `RasterImage.MaxSize` is 8192 pixels per side, which suits icons, while TombIDE accepts a
  square of 16384. Textures want the side bound raised and the pixel bound of each decode call to do the
  limiting, and the value is public, so it is settled before publication.
- **Parity with Pfim.** A TGA file that Tomb Editor loads through Pfim today must load the same, so the TGA files
  of the games are the test corpus.

### Prior art

Other ecosystems already split image formats this way:

- **Java:** TwelveMonkeys ImageIO ships one artifact per format. It reads PSD fully but writes it only in part,
  and it reads PCX without writing it.
- **Go:** `image/png` and `x/image/bmp` register with a shared `image.Decode`.
- **Rust:** one crate per format, which the `image` crate combines behind feature flags.

In .NET, SharpAstro.Codecs and Sdcb.SimdCodecs have started publishing one package per format with a facade that
detects the format. Their listings target net10.0, neither lists PCX or PSD, and their maintenance and licenses
are unverified (comparison of 2026-11-29). The SharpAstro facade detects a TGA only by the version 2 footer,
which is why the core here tries the codecs that the host lists instead of guessing.

The same comparison found that for PNG alone a well-tested codec beats a hand-written one, so `.Png` lands with
round-trip tests against images from other encoders.

### A filter choice for `RasterImage.Resize`, later

`Resize` picks its filter itself: an area filter when it shrinks and bilinear when it enlarges, in linear light on
premultiplied alpha.

An additive option could name the filter, with Area as the default, then Bilinear, Mitchell and Lanczos3. It would
use the separable form, which fits the two passes of tap tables that `Resize` already builds. A radial filter
(EWA, a windowed jinc) earns its cost only if rotation or perspective transforms ever join, and the scope rule
keeps them out.

Lanczos needs its results clamped in linear light on premultiplied alpha. Area or Mitchell stays the better
choice for small icons, where Lanczos rings.

The option is about 100 to 150 lines and its tests, and it waits for a host that enlarges images or shrinks them
by less than two, where the gain over Area shows.

### A faster profile for the PNG writer
Value 35 · S · `Nickelony.Toolkit.Imaging.Png`, or `Nickelony.Toolkit.NativeIcons` until the `Imaging` group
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
- **A `Nickelony.Toolkit.NativeIcons.Host` package** for the operating-system lookup and install of icons
  (`FileIconService`, `IconInstaller`) would serve no host alone, because it needs the icon decoding of
  `Nickelony.Toolkit.NativeIcons`, and a host that only writes icon files would save only the reference to
  `Nickelony.Toolkit.Subprocess` (owner, 2026-11-30).
- **`RectPacker` and `RectPackerTree`** pack rectangles into a texture atlas, which only an atlas tool needs.
- **`ImageQuantizer`** reduces an image to a palette, which is image processing, and the library plans none; the
  `Imaging` group under Leaning yes holds file formats only.
- **A split of the icon formats out of NativeIcons** (`IconFormats`) would move ICO and ICNS alone once the
  `Imaging` group takes `RasterImage`, PNG and BMP, and no host reads those two formats without the icon writers.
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
