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

### A filter choice for `RasterImage.Resize`, later
Value 20 · S · `Nickelony.Toolkit.Imaging`

`Resize` picks its filter itself: an area filter when it shrinks and bilinear when it enlarges, in linear light on
premultiplied alpha.

An additive option could name the filter, with Area as the default, then Bilinear, Mitchell and Lanczos3. It would
use the separable form, which fits the two passes of tap tables that `Resize` already builds. A radial filter
(EWA, a windowed jinc) earns its cost only if rotation or perspective transforms ever join, and the scope of the
[imaging guide](docs/ImagingGuide.md#what-the-group-holds) keeps them out.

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
- **`RectPacker` and `RectPackerTree`** pack rectangles into a texture atlas, which only an atlas tool needs.
- **`ImageQuantizer`** reduces an image to a palette, which is image processing, and the library plans none; the
  [`Imaging` group](docs/ImagingGuide.md#what-the-group-holds) holds file formats only.
- **A split of the icon formats out of NativeIcons** (`IconFormats`) would move ICO and ICNS alone now that the
  `Imaging` group holds `RasterImage`, PNG and BMP, and no host reads those two formats without the icon writers.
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
