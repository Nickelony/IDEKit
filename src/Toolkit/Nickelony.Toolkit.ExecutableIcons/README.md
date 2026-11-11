# Nickelony.Toolkit.ExecutableIcons

**Reads and replaces the application icon of a Windows executable** on any platform, in the [`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family: the images come back as the bytes of an ICO file, and a replacement rewrites the resource section of the PE image in managed code, so there is no `System.Drawing.Common` reference and no Windows API call.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.ExecutableIcons.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.ExecutableIcons)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package parses the PE image itself, so it also reads an executable that was copied to Linux or macOS. It keeps every other resource of the file when it replaces the icon, and the [shell integration guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ShellIntegrationGuide.md) owns the rewrite rules.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.ExecutableIcons --prerelease
```

```csharp
using Nickelony.Toolkit.ExecutableIcons;

// Read: pick the image for a size, or write the whole icon as an .ico file.
IconImageSet? icon = ExecutableIconReader.Read(@"C:\Games\PLAY.exe");
IconImage large = icon!.FindBestFit(256);
File.WriteAllBytes("play.ico", IconFileCodec.Encode(icon));

// Replace: the executable keeps its other resources and runs as before.
IconImageSet replacement = IconFileCodec.Decode(File.ReadAllBytes("tomb4.ico"));
await ExecutableIconWriter.ReplaceAsync(@"C:\Games\PLAY.exe", replacement);
```

## Remarks

- **An image is stored, not decoded.** An `IconImage` holds the PNG or the bitmap bytes that the ICO file holds, so a host decodes them with the imaging library it already uses.
- **The first icon group is the application icon.** The reader returns it, and a replacement changes it and leaves the others.
- **Only the resource section changes.** Every other section keeps its address. A section that has no room to grow moves behind the last one, and its old range stays as an empty section.
- **A replacement invalidates an Authenticode signature.** Sign the executable after the replacement.
- **An executable with no resource section is refused.** Adding a section to a file that has none is outside the package, and `NotSupportedException` says so.
- **`ReplaceAsync` publishes atomically.** The executable holds the old content or the new content, and a running process that holds the file open fails the call with an `IOException`.

## License

MIT © 2026 Kewin Kupilas.
