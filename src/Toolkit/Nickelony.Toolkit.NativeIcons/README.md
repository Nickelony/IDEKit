# Nickelony.Toolkit.NativeIcons

**Writes the icon of an application in the icon formats of Windows, macOS and Linux from one image, and looks up the icon the operating system shows for a file**, in the [`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family. It is plain managed code, with no native binary and no `System.Drawing.Common` reference: it reads and writes `.ico` and `.icns` files, and rewrites the icon group of a Windows executable on any host. It reads and scales the images through `Nickelony.Toolkit.Imaging`, `Nickelony.Toolkit.Imaging.Png` and `Nickelony.Toolkit.Imaging.Bmp`.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.NativeIcons.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.NativeIcons)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package holds two kinds of work. The writers take paths and bytes and never ask the operating system, so one machine builds the icons of every platform. The platform work in `Nickelony.Toolkit.NativeIcons.Platform` asks the running machine, and each call says when the machine cannot do it.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.NativeIcons --prerelease
```

One 1024 pixel PNG becomes a Windows executable icon, a macOS bundle icon and a Linux icon theme tree:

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
```

The icon the operating system shows for any file, as PNG or ICO bytes:

```csharp
using Nickelony.Toolkit.NativeIcons.Platform;

FileIconResult icon = new FileIconService().Get(@"C:\Docs\notes.txt", FileIconSizeKind.Jumbo);

if (icon.Outcome is FileIconOutcome.Found)
    File.WriteAllBytes("notes.ico", icon.ToIcoBytes());
```

## Remarks

- **A size the source cannot give is reported, not invented.** `IconTargetResult.MissingSizes` lists it, and `AllowUpscaling` enlarges the largest image when a build asks for it.
- **Each target keeps its own rules.** The executable gets bitmaps below 256 pixels and a PNG at 256, the bundle gets an `.icns` file and a `CFBundleIconFile` key edited in place in the XML `Info.plist`, and the Linux tree gets one PNG for each size below `share/icons/hicolor`.
- **A rewritten executable or bundle needs signing afterwards.** Both rewrites invalidate a signature, so the executable writer refuses a signed file unless `ExecutableIconOptions.RemoveSignature` removes the signature, and it grows a full section table or moves the base relocation section when the new resources do not fit in place.
- **The lookup answers with image bytes.** `FileIconService` reads the system image lists on Windows, `NSWorkspace` on macOS, and the MIME type and the icon theme on Linux, and a host turns the bytes into `System.Drawing.Icon`, a WPF `BitmapSource` or an Avalonia `WindowIcon`.

The [shell integration guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ShellIntegrationGuide.md) owns the per-platform behavior, the rewrite rules and the move from `IconUtilities`.

## License

MIT © 2018-2026 Kewin Kupilas.
