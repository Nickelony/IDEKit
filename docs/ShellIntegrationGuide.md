# Shell integration guide

`Nickelony.Toolkit.FileAssociation` associates a file extension with an application for the current user, and
`Nickelony.Toolkit.Icons` reads and replaces the application icon of a Windows executable. Neither needs
administrator rights, and neither calls `System.Drawing.Common`. This guide owns the per-platform behavior of the
association and the rewrite rules of the icon.

## File association

```csharp
using Nickelony.Toolkit.FileAssociation;

var service = new FileAssociationService();

FileAssociationResult result = service.Set(new FileAssociationRequest
{
    Extension = ".prj2",
    OpenWith = @"C:\Program Files\Tomb Editor\TombEditor.exe",
    Description = "TombEditor Project File",
    IconPath = @"C:\Program Files\Tomb Editor\Resources\te_file.ico",
});

if (result.Outcome is FileAssociationOutcome.Failed)
    ShowError(result.Detail);

bool associated = service.IsAssociatedWith(".prj2", @"C:\Program Files\Tomb Editor\TombEditor.exe");
service.Clear(".prj2");
```

One request model fits every platform, and the outcome says what the platform did with it.

| `FileAssociationOutcome` | Meaning |
| --- | --- |
| `Applied` | The operating system now holds the change. |
| `Unchanged` | It already held what the request asked for, and nothing was written. |
| `DeclaredAtBuildTime` | The platform fixes the association when the application is built, and nothing was written. |
| `Unsupported` | The platform has no association an application can set. |
| `Failed` | The operating system or a tool refused the change. `Detail` names the reason. |
| `OverriddenByUserChoice` | Windows only: the association is registered, but the user's own choice names another program and wins. `Detail` names that program. |

`CanApplyAtRunTime` tells a host before it asks, so a settings page can hide the control where the answer is
`DeclaredAtBuildTime` or `Unsupported`.

### Windows

The service writes below `HKEY_CURRENT_USER\Software\Classes`: the extension names a programmatic identifier, and the
identifier holds the description, the icon and the open command `"<exe>" "%1"`, and the service then tells the shell.
A machine-wide association is never touched, so it applies again after a `Clear`.

- **The choice of the user wins by default.** The shell stores the program that a user picked in the Windows settings
  apart from the classes, and that choice overrides every registration. `Set` registers the association, leaves the
  choice alone, and ends as `OverriddenByUserChoice` with the program in `Detail` while the choice names another
  program.
- **`ReplacesUserChoice` is the opt-in to replace it.** Set it on the request after the user asked this application to
  become the program for the extension. `Set` then deletes a choice that names another program, so the association
  takes effect.
- **A choice that names this association stays.** It is the user's yes, whatever the request says.
- **`Clear` removes the extension, its identifier and a choice that names that identifier.** A choice that names another
  program stays, because it is the user's.

`GetAssociatedExecutable` follows the choice of the shell first, then the merged classes of the user and the machine.

### Linux

The service writes a desktop entry (`applications/<identifier>.desktop`) and a MIME package
(`mime/packages/<identifier>.xml`) below `$XDG_DATA_HOME`, which defaults to `~/.local/share`. The package defines
`application/x-<identifier>` with one glob for the extension. The service runs `update-mime-database` on the MIME
folder, and `xdg-mime default` makes the entry the default application of the type.

- **`IconPath` or `IconName` is the icon of the application entry.** `IconName` writes the name of a theme icon, which
  [`IconThemeWriter`](#linux-icon-theme) installs, and wins over `IconPath`. A file manager picks the icon of a file from
  the icon theme, which the service does not install.
- **The entry has `NoDisplay=true`.** It stays out of the application menu.
- **`Clear` leaves one line of `mimeapps.list`.** The line names a type that the clear deleted, and `xdg-mime` has no
  command to remove it.
- **A missing tool is a `Failed` outcome.** `Detail` names the tool.

`GetAssociatedExecutable` asks `xdg-mime` for the type of an empty file with the extension, then for the default
application of that type, and reads the `Exec` key of its desktop entry.

### macOS

An application declares its document types in the `Info.plist` of its bundle, and Launch Services registers them when
it first sees the bundle. `Set` and `Clear` write nothing and return `DeclaredAtBuildTime`. The same requests render
the plist entries once, at build time:

```csharp
string entries = InfoPlistDocumentTypeBuilder.Build("com.example.editor", requests);
```

The result holds `CFBundleDocumentTypes` and `UTExportedTypeDeclarations`, to place inside the top-level `dict` of the
plist. `GetAssociatedExecutable` returns `null`, because macOS offers no query by extension.

## Executable icons

```csharp
using Nickelony.Toolkit.Icons;

IconImageSet? icon = ExecutableIconReader.Read(@"C:\Games\PLAY.exe");
IconImage image = icon!.FindBestFit(48);

await ExecutableIconWriter.ReplaceAsync(@"C:\Games\PLAY.exe", IconFileCodec.Decode(File.ReadAllBytes("game.ico")));
```

The package parses the PE image itself, so it runs on any platform and reads a Windows executable that was copied
elsewhere. An `IconImage` keeps the PNG or bitmap bytes of the ICO file unchanged; `IconFileCodec` converts a set to and
from the bytes of an `.ico` file, which holds no image larger than 256 pixels.

- **The application icon is the first group icon of the file.** The reader returns it, and a replacement changes it
  and leaves the other groups.
- **`ExecutableIconWriteOptions` chooses the resource ids.** `GroupId` writes the group under that number, replacing the
  group that has it, and `FirstImageId` numbers the images from there. The shell shows the group with the lowest
  number, so a lower `GroupId` than the existing ones makes the new icon the application icon. An image id that
  another group of the file uses throws `ArgumentException`.
- **The writer rebuilds the resource section.** It keeps every other resource, such as the manifest and the version,
  and recomputes the checksum when the file had one.
- **Every other section keeps its address.** The new resource section stays in place when it is the last section or
  still fits before the next one. Otherwise, it moves behind the last section, and its old range stays as an empty
  section named `.gap`, because the loader maps sections without a gap in the address space. The file offsets of
  what follows the old section, the security directory and the debug directory move with the bytes.
- **A rewrite invalidates an Authenticode signature.** Sign the executable after the replacement.
- **An executable with no resource section throws `NotSupportedException`.** The writer does not add a section to a
  file that has none, and a headers area with no room for the empty section throws the same exception.
- **`ReplaceAsync` publishes atomically.** The file holds its old content or the new one, and a running process that
  holds it open fails the call with an `IOException`.

### Images

An icon target needs the same picture at several sizes, so the package decodes, scales and encodes images in managed code
too:

```csharp
RasterImage large = PngCodec.Decode(File.ReadAllBytes("app-1024.png"));
RasterImage small = large.Resize(width: 32, height: 32);

IconImage stored = IconImage.FromPng(small);   // or IconImage.FromBitmap(small)
RasterImage pixels = stored.Decode();          // reads a PNG or a bitmap of any depth an ICO file holds
```

- **`PngCodec` reads every PNG layout.** It handles each color type and bit depth, the palette, `tRNS` transparency and
  Adam7 interlacing, verifies the chunk checksums, and refuses a file whose header claims more data than the file could
  hold. It ignores the color management chunks, so it takes the values as sRGB. The encoder writes RGB for an image
  with no transparent pixel and RGBA otherwise.
- **`RasterImage.Resize` averages in linear light.** A side that shrinks takes the area average of the pixels it covers,
  weighted by the share of each pixel, on premultiplied alpha. A flat color stays flat, a black and white checkerboard
  becomes the middle of linear light (sRGB 188, not 128), and an opaque edge next to transparent pixels keeps its color
  and gets no dark fringe. A side that grows interpolates linearly.
- **`IconImage.Decode` reads both stored forms.** A bitmap of 1, 4, 8, 16, 24 or 32 bits is read with its AND mask, and a
  32-bit bitmap whose alpha bytes are all zero takes its transparency from the mask. A run-length bitmap throws
  `InvalidDataException`.
- **`IconImage.FromBitmap` suits the small sizes.** Windows versions before Vista read only the bitmap form of an
  image in an ICO file, so keep PNG for the 256 pixel image.

### Sizes of an icon

One large image feeds every size a target wants:

```csharp
var source = new IconImageSet([IconImage.FromPng(PngCodec.Decode(File.ReadAllBytes("app-1024.png")))]);

IconResizeResult sized = source.ResizeTo([16, 32, 64, 128, 256, 512, 1024]);

byte[] icns = IcnsCodec.Encode(sized.Icon!);
```

- **An exact image wins.** A size that the icon holds keeps its stored bytes. Any other size scales the smallest larger
  square image down, so the detail of a small image that was drawn by hand survives.
- **A size the icon cannot give is reported, not invented.** `IconResizeResult.MissingSizes` lists it. Passing
  `allowUpscaling: true` enlarges the largest image instead and lists the size in `UpscaledSizes`.
- **`IcnsCodec` converts to and from an `.icns` file.** The encoder writes the PNG entries `icp4` to `icp6`, `ic07` to
  `ic10`, and `ic11` to `ic14`, which hold the retina variants of the half sizes with the same pixels. The decoder also
  reads the run-length coded RGB entries with their masks and the `ARGB` entries, and lists the types it cannot read,
  such as a JPEG 2000 image, in `IcnsDecodeResult.SkippedTypes`.

### macOS application bundle

```csharp
IconTargetResult result = await AppBundleIconWriter.WriteAsync("dist/Editor.app", source);
```

The writer scales the source to the sizes of `AppBundleIconOptions.Sizes` (every size of the `.icns` format by default),
writes `Contents/Resources/AppIcon.icns` and sets `CFBundleIconFile` to `AppIcon` in `Contents/Info.plist`. It runs on any
host, because it only writes files.

- **The property list keeps every other byte.** The writer scans the XML text and changes one value in place, or adds the key
  as the last entry of the root dictionary with the indentation of the entries before it. Comments, the order of the keys
  and the line terminators stay as they were.
- **The icon file is written first.** The property list never names a file that is missing.
- **A property list the writer cannot edit is an outcome.** A binary list ends as `BinaryPropertyList`, and `plutil -convert
  xml1 Info.plist` converts it. A text with no dictionary at its root ends as `UnsupportedPropertyList`, a bundle with no
  `Info.plist` as `InfoPlistMissing`, and nothing is written in any of them.
- **`CFBundleIconName` wins over the file.** macOS prefers the icon of an asset catalog that this key names. The writer
  builds no catalog, leaves the key alone, and says so in `IconTargetResult.Detail`.
- **A change to a bundle invalidates its code signature.** Sign the bundle after the write.

### Linux icon theme

```csharp
IconTargetResult result = await IconThemeWriter.WriteAsync(
    rootPath: "dist/AppDir/usr",
    iconName: "tomb-editor",
    source,
    new IconThemeOptions { Svg = File.ReadAllBytes("tomb-editor.svg") });
```

The writer scales the source to each size of `IconThemeOptions.Sizes` (16, 22, 24, 32, 48, 64, 128, 256 and 512 by
default) and writes `{root}/share/icons/hicolor/{N}x{N}/apps/tomb-editor.png` for each, plus
`scalable/apps/tomb-editor.svg` when the options carry an SVG. The root is the prefix of an installation: a staging
folder for an AppImage, a Debian package or a Flatpak, or `~/.local` for the current user.

- **The desktop entry names the icon.** Set `FileAssociationRequest.IconName` to the same `iconName`, and the Linux
  desktop entry of the association gets `Icon=tomb-editor`, which the theme lookup resolves at the size it needs.
  `IconPath` names one file instead, and `IconName` wins when both are set.
- **`ThemeName` and `Context` choose the folders.** `hicolor` and `apps` are the defaults. A file type icon goes to
  `Context = "mimetypes"` under a name such as `application-x-prj2`.
- **The writer does not draw the SVG.** It copies the bytes, so the PNG files still come from the source images.
- **The tree has no `index.theme`.** The writer is meant for `hicolor`, whose definition every system holds.

### Results of the writers

A writer that works on files returns an `IconTargetResult` and throws for a bad argument only. `Kind` is an
`IconTargetKind` that names the target, `WrittenFiles` lists the full paths it created or replaced, and `MissingSizes`
and `UpscaledSizes` list the sizes the source could not give and the sizes it gave by enlargement.

| `IconTargetOutcome` | Meaning |
| --- | --- |
| `Written` | Every requested size was written. |
| `WrittenWithMissingSizes` | The icon was written, and `MissingSizes` lists the sizes the source lacked. |
| `NoImages` | The source had no image for any requested size, and nothing was written. |
| `TargetNotFound` | The executable, the bundle or the folder does not exist. |
| `NotAnExecutable` | The file is no PE image, or its resources are malformed. |
| `NoResourceSection` | The executable has no resource section, and the writer adds none. |
| `InfoPlistMissing` | The bundle has no `Contents/Info.plist`. |
| `BinaryPropertyList` | The `Info.plist` is a binary list, which the writer does not edit. |
| `UnsupportedPropertyList` | The `Info.plist` is no XML list with a dictionary at its root. |
| `Failed` | A file could not be read or written. `Detail` names the reason. |
| `Canceled` | The token canceled the write. |

A host that switches over the outcome keeps a default branch, because the set can grow.

## The icon of any file

```csharp
using Nickelony.Toolkit.Icons.Host;

var icons = new FileIconService();

FileIconResult result = icons.Get(@"C:\Docs\notes.txt", FileIconSizeKind.Jumbo);

if (result.Outcome is FileIconOutcome.Found)
    File.WriteAllBytes("notes.ico", result.ToIcoBytes());   // or result.Image.Data, the PNG
```

`FileIconService` asks the operating system for the icon it shows for a file or a folder and answers with image bytes,
so a host turns them into the image type it already uses. The lookup is host work: it asks the machine it runs on, and
`IsAvailable` tells a host before it asks. It sits in the `Nickelony.Toolkit.Icons.Host` namespace, apart from the
writers, which only write files.

| `FileIconSizeKind` | Nominal edge |
| --- | --- |
| `Small` | 16 pixels |
| `Large` | 32 pixels |
| `ExtraLarge` | 48 pixels |
| `Jumbo` | 256 pixels |

- **The image has the size the system gave.** `FileIconResult.Image` holds a PNG whose width and height state it, and the
  size can differ from the nominal edge: an executable with no large icon gets a smaller one. A host compares the sizes
  of two asks to find out whether the system has a larger icon at all.
- **A `FileIconRequest` asks for a pixel size.** `PixelSize` replaces the shell size with an edge: Windows takes the
  nearest shell size above it, macOS renders the size asked for, and Linux takes the nearest size of the icon theme.
- **The outcome says why there is no icon.** `NotFound` means the path does not exist, `NoIcon` means the system knows no
  icon for it, `Unsupported` means the operating system offers no lookup, and `Failed` carries a reason in `Detail`.
  A host that switches over `FileIconOutcome` keeps a default branch.

### Windows

The service asks the shell for the index of the icon of the path, opens the system image list of the size (`SHGetFileInfoW`
and `SHGetImageList`), and reads the color and mask bitmaps of the icon handle (`GetIconInfo` and `GetDIBits`). It uses
no `System.Drawing`. The icon comes without the overlays, and an icon without an alpha channel takes its transparency
from the mask.

