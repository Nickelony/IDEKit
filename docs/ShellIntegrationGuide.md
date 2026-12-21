# Shell integration guide

`Nickelony.Toolkit.FileAssociation` associates a file extension with an application for the current user, and
`Nickelony.Toolkit.NativeIcons` writes the icon of an application for Windows, macOS and Linux and looks up the icon
of a file. Neither needs administrator rights, and neither calls `System.Drawing.Common`. This guide owns the
per-platform behavior of the association, the rules of the icon writers and the lookup of file icons.

## File association

```csharp
using Nickelony.Toolkit.FileAssociation;

var service = new FileAssociationService();

FileAssociationResult result = service.Set(new FileAssociationRequest
{
    Extension = ".prj2",
    ExecutablePath = @"C:\Program Files\Tomb Editor\TombEditor.exe",
    Description = "TombEditor Project File",
    IconPath = @"C:\Program Files\Tomb Editor\Resources\te_file.ico",
});

if (result.Outcome is FileAssociationOutcome.Failed)
    ShowError(result.Message);

bool associated = service.IsAssociatedWith(".prj2", @"C:\Program Files\Tomb Editor\TombEditor.exe");
service.Clear(".prj2", @"C:\Program Files\Tomb Editor\TombEditor.exe");
```

One request model fits every platform, and the outcome says what the platform did with it.

| `FileAssociationOutcome` | Meaning |
| --- | --- |
| `Applied` | The operating system now holds the change. |
| `Unchanged` | It already held what the request asked for, and nothing was written. |
| `DeclaredAtBuildTime` | The platform fixes the association when the application is built, and nothing was written. |
| `Unsupported` | The platform has no association an application can set. |
| `Failed` | The operating system or a tool refused the change. `Message` names the reason, and `Exception` holds the registry, file or start failure that the service caught (`null` for a tool that started and ended with an error). |
| `OverriddenByUserChoice` | Windows only: the association is registered, but the user's own choice names another program and wins. `Message` says so in a sentence, and `UserChoiceIdentifier` holds the identifier of that program. |

`CanApplyAtRunTime` tells a host before it asks, so a settings page can hide the control where the answer is
`DeclaredAtBuildTime` or `Unsupported`. A host that switches over `FileAssociationOutcome` keeps a default branch,
because the set can grow.

### Windows

The service writes below `HKEY_CURRENT_USER\Software\Classes`: the extension names a programmatic identifier, and the
identifier holds the description, the icon and the open command `"<exe>" "%1"`, and the service then tells the shell.
A machine-wide association is never touched, so it applies again after a `Clear`.

- **The choice of the user wins by default.** The shell stores the program that a user picked in the Windows settings
  apart from the classes, and that choice overrides every registration. `Set` registers the association, leaves the
  choice alone, and ends as `OverriddenByUserChoice` with the program in `UserChoiceIdentifier` while the choice names
  another program.
- **`ReplaceUserChoice` is the opt-in to replace it.** Set it on the request after the user asked this application to
  become the program for the extension. `Set` then deletes a choice that names another program, so the association
  takes effect.
- **A choice that names this association stays.** It is the user's yes, whatever the request says.
- **`Clear` removes this application's registration only.** It resets the default of the extension when the default
  names the identifier, deletes the identifier's own registration, and deletes a choice that names the identifier.
  A choice that names another program stays, because it is the user's. Another program's registration of the same
  extension, such as an editor that serves several extensions, stays as well. The clear acts only when the open
  command of the identifier names the executable passed, so a second copy of one executable name, which resolves
  the same identifier, cannot remove the registration of the first.

`GetAssociatedExecutablePath` follows the choice of the shell first, then the merged classes of the user and the
machine, and returns the program of the open command as written, with environment variables expanded.

### Linux

The service writes a desktop entry (`applications/<identifier>.desktop`) and a MIME package
(`mime/packages/<identifier>.xml`) below `$XDG_DATA_HOME`, which defaults to `~/.local/share`. The package defines
`application/x-<identifier>` with one glob for the extension. The service runs `update-mime-database` on the MIME
folder, and `xdg-mime default` makes the entry the default application of the type.

- **`IconPath` or `IconName` is the icon of the application entry.** `IconName` writes the name of a theme icon, which
  [`IconThemeWriter`](#linux-icon-theme) installs, and wins over `IconPath`. A file manager picks the icon of a file from
  the icon theme, which the service does not install.
- **The entry has `NoDisplay=true`.** It stays out of the application menu.
- **`Clear` deletes the two files that carry the identifier.** A desktop entry or a MIME package of another program
  stays, even when it declares the same glob.
- **`Clear` leaves one line of `mimeapps.list`.** The line names a type that the clear deleted, and `xdg-mime` has no
  command to remove it.
- **A missing tool is a `Failed` outcome.** `Message` names the tool.
- **The calls block, so a host makes them off the UI thread.** On Windows a call takes milliseconds. On Linux, `Set` and
  `Clear` run `update-mime-database`, `update-desktop-database` and `xdg-mime`, and `GetAssociatedExecutablePath` and
  `IsAssociatedWith` run `xdg-mime`; each tool is bounded at 20 seconds, plus the grace periods of the process runner.

`GetAssociatedExecutablePath` asks `xdg-mime` for the type of an empty file with the extension, then for the default
application of that type, and reads the `Exec` key of its desktop entry. The program can be a bare file name such as
`code`. `IsAssociatedWith` looks a bare name up in the folders of `PATH` and compares full paths, and compares file
names when `PATH` does not hold the program, so the answer never depends on the working directory.

### macOS

An application declares its document types in the `Info.plist` of its bundle, and Launch Services registers them when
it first sees the bundle. `Set` and `Clear` write nothing and return `DeclaredAtBuildTime`. The same requests render
the plist entries once, at build time:

```csharp
string entries = InfoPlistDocumentTypeBuilder.Build("com.example.editor", requests);
```

The result holds `CFBundleDocumentTypes` and `UTExportedTypeDeclarations`, to place inside the top-level `dict` of the
plist. `GetAssociatedExecutablePath` returns `null`, because macOS offers no query by extension.

## Application icons

`Nickelony.Toolkit.NativeIcons` writes the icon of an application for Windows, macOS and Linux from one set of
images, and looks up the icon the operating system shows for a file. It holds two kinds of work, kept apart in the
API:

- **The writers work on files.** They take paths and bytes, call no operating system and ask no platform check, so a
  build on Linux patches a Windows `.exe`, a build on Windows lays out a macOS bundle icon, and a build on macOS lays
  out the Linux icon files. They live in the `Nickelony.Toolkit.NativeIcons` namespace and report what they wrote.
- **The host work asks or changes the running machine.** The lookup of a file icon, the installation of icons for the
  current user and the notification of the Windows shell live in `Nickelony.Toolkit.NativeIcons.Platform`, and each
  answers with an outcome that says when the machine cannot do it.

### One image for every platform

```csharp
using Nickelony.Toolkit.Imaging;
using Nickelony.Toolkit.Imaging.Png;
using Nickelony.Toolkit.NativeIcons;

ImageDecodeResult decoded = PngCodec.Decode(File.ReadAllBytes("app-1024.png"));

var source = new IconImageSet([IconImage.FromPng(decoded.Succeeded ? decoded.Image : throw new InvalidDataException(decoded.Message))]);

ApplicationIconResult result = await ApplicationIconWriter.WriteAsync(new ApplicationIconRequest
{
    Source = source,
    ExecutablePath = @"dist\win\Editor.exe",
    BundlePath = "dist/mac/Editor.app",
    ThemePrefixFolderPath = "dist/linux/AppDir/usr",
    ThemeIconName = "tomb-editor",
});

foreach (IconTargetResult target in result.Targets)
    Console.WriteLine($"{target.Kind}: {target.Outcome}, missing sizes {string.Join(", ", target.MissingSizes)}");
```

A target is written when its path is set: `ExecutablePath` and `IcoFilePath` for Windows, `BundlePath` and `IcnsFilePath`
for macOS, and `ThemePrefixFolderPath` with `ThemeIconName` for Linux. Each target scales the source to its own sizes, so the
writer produces every size from the 1024 pixel image and the tables below tell what each target holds.

| Target | Sizes in pixels | Stored as |
| --- | --- | --- |
| Windows executable and `.ico` file | 16, 20, 24, 32, 40, 48, 64, 256 (`WindowsSizes`) | a 32-bit bitmap below 256, PNG at 256 |
| macOS bundle and `.icns` file | 16, 32, 64, 128, 256, 512, 1024 (`BundleOptions.Sizes`) | PNG, with the retina entries |
| Linux icon theme | 16, 22, 24, 32, 48, 64, 128, 256, 512 (`ThemeOptions.Sizes`) | one PNG file for each size |

- **A size the source cannot give is reported, not invented.** The source must be at least as large as the largest size
  of a target to fill it. A smaller source gives the sizes it can, ends the target as `WrittenWithMissingSizes` and
  lists the rest in `MissingSizes`. `AllowUpscaling = true` enlarges the largest image instead and lists the sizes in
  `UpscaledSizes`. The flag of the request turns upscaling on for every target. A target also enlarges when its own
  `BundleOptions` or `ThemeOptions` set `AllowUpscaling`, so the options turn it on for the targets they configure, and
  the Windows targets take the request flag alone.
- **One failure stops one target.** A binary property list, an executable with no resource section or with a signature
  or layout that the writer cannot rewrite, an unwritable folder or a source image with damaged data is the outcome of its target, and the other targets are still written.
- **A bad request writes nothing.** The writer checks the paths and the icon name of every target before it writes the
  first, so the `ArgumentException` for a blank path or an invalid icon name leaves every target as it was.
- **Every file is written atomically.** A reader sees the old file or the complete new one.
- **A rewritten executable or bundle needs signing afterwards.** Both rewrites invalidate a signature.

### Windows executable and ICO file

```csharp
IconImageSet? icon = ExecutableIconReader.Read(@"C:\Games\PLAY.exe");
IconImage image = icon!.FindBestFit(48);

await ExecutableIconWriter.ReplaceAsync(@"C:\Games\PLAY.exe", IcoCodec.Decode(File.ReadAllBytes("game.ico")));
```

The package parses the PE image itself, so it runs on any platform and reads a Windows executable that was copied
elsewhere. An `IconImage` keeps the PNG or bitmap bytes of the ICO file unchanged; `IcoCodec` converts a set to and
from the bytes of an `.ico` file, which holds no image larger than 256 pixels.

- **The application icon is the first group icon of the file.** The reader returns it, and a replacement changes it
  and leaves the other groups. Named groups come first, so the application icon of a Delphi, Lazarus, Visual Basic 6
  or MFC build is its `MAINICON`, and otherwise it is the group with the lowest number.
- **The reader reads the headers and the resource section, and no more.** `Read(path)` leaves the rest of the file
  on disk and holds the resource section, which is at most 256 MiB, plus a copy of the icon and group icon resources in
  it, so an icon library costs about twice its section. `Read(bytes)` reads the image in place and copies those
  resources only. The returned `IconImageSet` holds every image of the icon, so a host reads each file once, keeps the
  set, and asks it for each size with `FindBestFit`.
- **The reader refuses a resource tree that is larger than its section.** A directory that the tree lists twice, more
  entries than the section holds or than 1,048,576, names that are together longer than the section, and overlapping
  payloads that together pass it throw `InvalidDataException`, and a rewrite refuses the same trees. Only a read
  refuses a resource section over 256 MiB. Data entries that list one payload are fine, as Visual Studio's resource
  compiler writes them. The reader enters the icon and group icon resources only, so a damaged resource of another type
  does not fail it.
- **`ExecutableIconOptions` chooses the resource ids.** `GroupId` writes the group under that number, replacing the
  group that has it, and `FirstImageId` numbers the images from there. The shell shows the group with the lowest
  number, so a lower `GroupId` than the existing ones makes the new icon the application icon. A number cannot sort
  before a named group, so when the first group is named and no group has the `GroupId`, the writer replaces the named
  group and keeps its name. An image id that another group of the file uses throws `ArgumentException`. A new group
  takes the language of the first group of the file, and a replaced group keeps its own. `RemoveSignature` lets the
  writer rewrite a signed executable by removing its signature, as the warning below says.
- **The writer rebuilds the resource section.** It keeps every other resource, such as the manifest and the version,
  and recomputes the checksum when the file had one.
- **Every section that holds code or data keeps its address.** The writer takes the first placement of the new resource
  section that the layout of the file allows:
  1. **In place**, when the resource section is the last section or the new section still fits before the next one.
  2. **Behind the last section**, when the section table has a free slot, which is a slot whose bytes are all zero.
     The old range stays as an empty section named `.gap`, because the loader maps sections without a gap in the
     address space.
  3. **Behind the last section after the headers grow**, when the section table is full. The header area grows by one
     file alignment block when the first section starts far enough behind it, which is the case for a 0x200 byte header
     area and a first section at 0x1000 or more. The data of every section moves back by the block, and the writer
     updates every file offset the file carries: the section table, the pointer to the COFF symbol table and the debug
     directory entries. A file whose sections are aligned below a page cannot move its data, so it cannot grow.
  4. **In place with the section behind it moved up**, when the headers cannot grow and only the base relocation section
     follows the resources. The section moves by the added address space, and the base relocation directory, the size
     of the image and the file offsets follow it.

  The file offsets of what follows the old section move with the bytes in every placement, and the checksum is
  recomputed when the file had one. Data appended behind the sections that no header points at, such as the payload of
  an installer or a .NET single-file bundle, is found by its own file offset, so no placement moves it. The writer
  keeps the raw size of the resource section, padded with zeros, when the new resources fit in it, and otherwise it
  refuses the file, so a build writes the icon before it appends the data. An executable that stores a file offset of
  its own sections in its code or data still loses what the offset points at when a section moves.

> [!WARNING]
> A rewrite invalidates an Authenticode signature, so the writer refuses a signed executable with a
> `NotSupportedException`, and `IconTargetOutcome.UnsupportedExecutable` reports it for a target.
> `ExecutableIconOptions.RemoveSignature = true` removes the signature instead: the writer cuts the certificate off
> the file and empties the security directory. Sign the executable after the replacement.

- **An executable with no resource section throws `NotSupportedException`.** The writer does not add a section to a
  file that has none.
- **A layout with no placement throws `NotSupportedException` too.** The message names the constraint that blocks each
  placement: a full section table, a header area that cannot grow, a section behind the resources that something
  other than the base relocation table refers to, and data behind the sections that the new resources would move.
- **`ReplaceAsync` publishes atomically.** The file holds its old content or the new one, and a running process that
  holds it open fails the call with an `IOException`.

### Images

An icon target needs the same picture at several sizes, so the package reads and scales images in managed code through
the packages of the [imaging guide](ImagingGuide.md): `RasterImage` and its resize come from `Nickelony.Toolkit.Imaging`,
`PngCodec` from `Nickelony.Toolkit.Imaging.Png`, and the bitmaps of an icon decode through `BmpCodec` from
`Nickelony.Toolkit.Imaging.Bmp`:

```csharp
using Nickelony.Toolkit.Imaging;
using Nickelony.Toolkit.Imaging.Png;
using Nickelony.Toolkit.NativeIcons;

ImageDecodeResult decoded = PngCodec.Decode(File.ReadAllBytes("app-1024.png"));

RasterImage large = decoded.Succeeded ? decoded.Image : throw new InvalidDataException(decoded.Message);
RasterImage small = large.Resize(width: 32, height: 32);

IconImage stored = IconImage.FromPng(small);   // or IconImage.FromBitmap(small)
RasterImage pixels = stored.Decode();          // reads a PNG or a bitmap of any depth an ICO file holds
```

- **The imaging guide owns the readers.** It states what `PngCodec` and `BmpCodec` read, the pixel bounds of a decode
  and how `RasterImage.Resize` averages.
- **`IconImage.Decode` reads both stored forms.** A bitmap of 1, 4, 8, 16, 24 or 32 bits is read with its AND mask. A 32-bit
  bitmap keeps its alpha when any stored alpha byte is above zero, so its mask is ignored even when every alpha byte is
  255, and it takes its transparency from the mask when every alpha byte is zero, as Windows draws it. A 16-bit bitmap keeps
  the alpha of its masks where it has an alpha mask, and every other depth takes its transparency from the mask. A
  run-length bitmap throws `InvalidDataException`.
- **`IconImage.FromBitmap` suits the small sizes.** Windows versions before Vista read only the bitmap form of an
  image in an ICO file, so keep PNG for the 256 pixel image.

### Sizes of an icon

One large image feeds every size a target wants:

```csharp
IconResizeResult sized = source.ResizeTo([16, 32, 64, 128, 256, 512, 1024]);

byte[] icns = IcnsCodec.Encode(sized.Icon!);
```

- **An exact image wins.** A size that the icon holds keeps its stored bytes. Any other size scales the smallest larger
  square image down, so the detail of a small image that was drawn by hand survives. A size that `ResizeTo` produces is
  stored as PNG.
- **A writer that takes an `IconImageSet` stores the images as given.** `ExecutableIconWriter.Replace` and
  `IcoCodec.Encode` keep each image in the form it has, so a set from `ResizeTo` writes PNG at every size it scaled,
  and an image of exactly a requested size keeps its stored form. A file with PNG at the small sizes is read by every
  Windows version that .NET 8 runs on. `ApplicationIconWriter` stores the sizes
  below 256 as bitmaps, the form that readers before Vista need, and PNG at 256, as the table above says; the choice
  is internal to it.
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
  xml1 Info.plist` converts it. A text with no dictionary at its root, and a file that is not UTF-8 because its bytes
  are invalid or its XML declaration names another encoding, end as `UnsupportedPropertyList`, a bundle with no
  `Info.plist` as `InfoPlistMissing`, and nothing is written in any of them.
- **`CFBundleIconName` wins over the file.** macOS prefers the icon of an asset catalog that this key names. The writer
  builds no catalog, leaves the key alone, and says so in `IconTargetResult.Message`.
- **A change to a bundle invalidates its code signature.** Sign the bundle after the write.

### Linux icon theme

```csharp
IconTargetResult result = await IconThemeWriter.WriteAsync(
    prefixFolderPath: "dist/AppDir/usr",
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

`ApplicationIconWriter`, `AppBundleIconWriter` and `IconThemeWriter` return an `IconTargetResult` and throw for a bad
argument only. `Kind` is an `IconTargetKind` that names the target, `WrittenPaths` lists the full paths it created or
replaced, and `MissingSizes` and `UpscaledSizes` list the sizes the source could not give and the sizes it gave by
enlargement.

`ExecutableIconWriter` is the exception: `Replace` and `ReplaceAsync` are transforms, as `IcoCodec.Encode` is, and they
throw for the refusals that `ApplicationIconWriter` reports as `UnsupportedExecutable`, `NoResourceSection` and
`NotAnExecutable`: a `NotSupportedException` for a signed file, a file with no resource section or a layout with no
placement, and an `InvalidDataException` for bytes that are no PE image. A host that needs the signature before it
writes anything, such as to show that it would be lost, calls `ExecutableIconReader.IsSigned(bytes)`, which throws
`InvalidDataException` for bytes that are no PE image.

| `IconTargetOutcome` | Meaning |
| --- | --- |
| `Written` | Every requested size was written. |
| `WrittenWithMissingSizes` | The icon was written, and `MissingSizes` lists the sizes the source lacked. |
| `NoImages` | The source had no image for any requested size, and nothing was written. |
| `TargetNotFound` | The executable, the bundle or the folder does not exist. |
| `NotAnExecutable` | The file is no PE image, or its headers or resources are malformed. |
| `NoResourceSection` | The executable has no resource section, and the writer adds none. |
| `UnsupportedExecutable` | The executable is signed and the options keep the signature, or its layout allows no placement of the new resource section. `Message` names the constraint. |
| `InfoPlistMissing` | The bundle has no `Contents/Info.plist`. |
| `BinaryPropertyList` | The `Info.plist` is a binary list, which the writer does not edit. |
| `UnsupportedPropertyList` | The `Info.plist` is no XML list with a dictionary at its root, or it is not UTF-8. |
| `Failed` | A file could not be read or written. `Message` names the reason. |
| `Canceled` | The token canceled the write. |

A host that switches over the outcome keeps a default branch, because the set can grow.

When a writer turned a caught exception into the result (`Failed`, `NotAnExecutable`, `NoResourceSection`,
`UnsupportedExecutable` and `UnsupportedPropertyList` come from one), `IconTargetResult.Exception` holds it and
`Message` carries its message. A refusal that the writer detects itself, such as `TargetNotFound`, has no exception.

## The icon of any file

```csharp
using Nickelony.Toolkit.NativeIcons.Platform;

var icons = new FileIconService();

FileIconResult result = icons.Get(@"C:\Docs\notes.txt", FileIconSizeKind.Jumbo);

if (result.Outcome is FileIconOutcome.Found)
    File.WriteAllBytes("notes.ico", result.ToIcoBytes());   // or result.Image.Data, the PNG
```

`FileIconService` asks the operating system for the icon it shows for a file or a folder and answers with image bytes,
so a host turns them into the image type it already uses. The lookup is host work: it asks the machine it runs on, and
`IsAvailable` tells a host before it asks.

| `FileIconSizeKind` | Nominal edge |
| --- | --- |
| `Small` | 16 pixels |
| `Large` | 32 pixels |
| `ExtraLarge` | 48 pixels |
| `Jumbo` | 256 pixels |

`FileIconSizeKind` names the four Windows shell sizes and does not grow. `FileIconRequest.PixelSize` asks for any other
edge.

- **The image has the size the system gave.** `FileIconResult.Image` holds a PNG whose width and height state it, and the
  size can differ from the nominal edge: an executable with no large icon gets a smaller one. A host compares the sizes
  of two asks to find out whether the system has a larger icon at all.
- **A `FileIconRequest` asks for a pixel size.** `PixelSize` replaces the shell size with an edge: Windows takes the
  nearest shell size above it, macOS renders the size asked for, and Linux takes the nearest size of the icon theme.
- **The lookup blocks, so a host calls it off the UI thread.** On Windows and macOS it takes milliseconds. On Linux it
  starts `xdg-mime` and `gsettings`, which can take a few hundred milliseconds and, for a tool that hangs, up to its
  10-second timeout plus the grace periods of the process runner.
- **The outcome says why there is no icon.** `NotFound` means the path does not exist, `NoIcon` means the system knows no
  icon for it, `Unsupported` means the operating system offers no lookup, and `Failed` carries a reason in `Message`,
  and `Exception` holds the exception that the lookup caught, when there was one.
  A host that switches over `FileIconOutcome` keeps a default branch.

### Windows

The service asks the shell for the index of the icon of the path, opens the system image list of the size (`SHGetFileInfoW`
and `SHGetImageList`), and reads the color and mask bitmaps of the icon handle (`GetIconInfo` and `GetDIBits`). It uses
no `System.Drawing`. The icon comes without the overlays, and an icon without an alpha channel takes its transparency
from the mask.

- **A jumbo icon that the shell filled from a smaller one is cut to size.** The jumbo list always holds 256 pixels, and
  for a file whose icon has no image that large the shell draws the extra large image into the top-left corner of an
  empty canvas. The service cuts that corner out when nothing else is visible, so the jumbo result is as wide as the
  extra large one and the comparison of the two widths tells that the file has no larger icon.

### macOS

The service asks `NSWorkspace` for the icon of the path through the Objective-C runtime (`objc_msgSend` in
`libobjc.dylib`), draws it into an off-screen bitmap of the size asked for, and returns the bitmap as a PNG with straight
alpha. The image has exactly the size asked for, because AppKit scales the nearest representation of the icon.

### Linux

The service finds the MIME type of the path and the icon of that type in the icon theme the desktop is set to.

- **The type comes from the MIME database.** A literal name beats a glob, and a glob of a higher weight and then a longer
  pattern beats the others. A name that no glob matches goes to `xdg-mime query filetype`, which also reads the magic
  numbers, and then to a look at the content that tells an empty file, an ELF binary, a script and text from the rest.
- **The icon names come from the type.** The service tries the name from the `icons` file of the database, the type
  with its slash written as a dash (`text-plain`), and the generic icon (`text-x-generic`), and a folder gets `folder`.
- **The theme follows the setting of the desktop.** A KDE session reads `kdeglobals` and takes `breeze`, the default of
  KDE, when the file names no theme, and any other session asks `gsettings` and then `settings.ini` of GTK 4 and GTK 3.
  The service looks the icon up by the algorithm of the freedesktop icon theme specification: the size folders that
  serve the size, otherwise the nearest, in the theme, its parents and `hicolor`, then the loose files of the pixmaps
  folder. It reads the setting when it first needs it and keeps the name.
- **A host that can draw SVG opts in.** `FileIconRequest.AllowVector` is `false` by default, so a lookup looks for PNG
  files and goes on to the next icon name, and `FileIconService.Get(path, size)` answers raster images only. A host
  that sets `AllowVector` to `true` gets `FoundVector` from a theme with only SVG files, and `FileIconResult.Svg`
  holds the file, because the package draws no vector graphics. Each theme tries a PNG and an SVG file in a size
  folder before the lookup moves on to the next theme, so an SVG of the theme wins over a PNG of `hicolor`.

## Installing icons for the current user

The writers put icons in a staging folder or a bundle. `IconInstaller` makes them show up on the running machine,
each by the way its operating system learns of new icons:

```csharp
using Nickelony.Toolkit.NativeIcons.Platform;

var installer = new IconInstaller();

IconInstallResult linux = await installer.InstallLinuxThemeAsync("dist/AppDir/usr");
IconInstallResult windows = installer.NotifyWindowsShell();
IconInstallResult mac = installer.TouchMacOSBundle("/Applications/Editor.app");
```

- **Linux copies the staged theme into `~/.local/share/icons` and runs `gtk-update-icon-cache`.** A missing cache tool
  or a failed refresh is a note in `Message` and no failure, because a desktop reads the folder again on its own.
  A copy or a touch that fails answers `Failed`, with the exception in `IconInstallResult.Exception`.
- **Windows tells the shell that icons changed,** so it drops the icons it cached for files.
- **macOS sets the modification time of the bundle to now,** so Finder reads its icon again.
- **Each operation answers `Unsupported` on another operating system.** `IconInstallOutcome` also has `Installed`,
  `NothingToInstall` for a missing staged theme or bundle, `Failed` and `Canceled`. A host that switches over
  `IconInstallOutcome` keeps a default branch, because the set can grow.

## Using the bytes in a UI toolkit

The lookup and the writers hand out PNG and ICO bytes, and each toolkit reads them with the decoder it already has:

```csharp
FileIconResult result = icons.Get(path, FileIconSizeKind.Large);
byte[] png = result.Image!.Data.ToArray();
byte[] ico = result.ToIcoBytes();

// Windows Forms: System.Drawing.Icon reads the ICO bytes.
using var drawingIcon = new System.Drawing.Icon(new MemoryStream(ico));

// WPF: a BitmapSource reads the PNG or ICO bytes.
BitmapSource wpfImage = BitmapFrame.Create(new MemoryStream(png), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);

// Avalonia: a WindowIcon reads the PNG or ICO bytes.
var windowIcon = new WindowIcon(new MemoryStream(png));
```

`RasterImage` gives the straight RGBA bytes of a decoded image for a toolkit that wants the pixels, and
`IcoCodec.Encode` turns a set of images into the bytes of an `.ico` file.

## Moving from IconUtilities

`IconUtilities` 1.0.2 injected and extracted icons on Windows over `System.Drawing.Common`. Every call has a home in
`Nickelony.Toolkit.NativeIcons`, and the table says whether the result is the same.

| `IconUtilities` | Now | Same result |
| --- | --- | --- |
| `ExtractIcon(path, IconSize.Small)`, `Large`, `ExtraLarge`, `Jumbo` | `FileIconService.Get(path, FileIconSizeKind.Small)` and the other three | Yes: the pixels equal those of `ExtractIcon` for a document, a folder and an executable at the four sizes, except a jumbo icon the shell filled from the extra large one, which is cut to that size. The icon is a PNG in `Image.Data` and not a `System.Drawing.Icon`. A path that does not exist is the outcome `NotFound` and not a `FileNotFoundException`. |
| `ExtractIcon(...).ToBitmap()` | `Image.Decode()` gives `RasterImage`, `Image.Data` gives the PNG bytes | Yes for the pixels; a toolkit reads the bytes as the section above shows. |
| The low-resolution check `jumbo.Width == extraLarge.Width` | The same comparison of `Image.Width` | Yes: the image has the size the system gave, and a jumbo image that the shell filled from the extra large one is cut to that size. |
| `InjectIcon(exe, ico)` | `ExecutableIconWriter.ReplaceAsync(exe, IcoCodec.Decode(bytes))` | Yes for the images, which read back byte for byte. The default replaces the first group icon of the file under its own id, where `InjectIcon` writes group 1. |
| `InjectIcon(exe, ico, groupId, baseId)` | `ReplaceAsync(exe, icon, new ExecutableIconOptions { GroupId = groupId, FirstImageId = baseId })` | Yes: the group and image ids are the same, and the executable runs. A new group takes the language of the first group of the file and not the neutral language. |
| The shell notification at the end of `InjectIcon` | `IconInstaller.NotifyWindowsShell()` | A separate call: the writer does not touch the running machine. |
| Windows only, over `BeginUpdateResource` | The same call on any host, over a managed rewrite of the resource section | A running executable fails the call with an `IOException`. `InjectIcon` ignored the result of its update calls, so it could fail without a sign. A signed executable throws `NotSupportedException` unless `RemoveSignature` is set, where `InjectIcon` left an invalid signature in the file. |
| Icon of a file on macOS or Linux | `FileIconService` on those systems | New: `IconUtilities` had no lookup there. |
| Icons of a macOS bundle or a Linux tree | `AppBundleIconWriter`, `IconThemeWriter`, `ApplicationIconWriter` | New. |
