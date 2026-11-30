# Nickelony.Toolkit.Imaging

**The core of the image file packages**: an image of 8-bit red, green, blue and alpha pixels with a resize, the contracts that a format package implements, and the conversions that formats share, in the [`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.Imaging.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.Imaging)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package holds no file format. A host takes it with the format packages it needs, such as `Nickelony.Toolkit.Imaging.Png` and `Nickelony.Toolkit.Imaging.Bmp`, and no package bundles them. All of it is managed code, so it runs on every platform with no native library and no `System.Drawing`.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.Imaging --prerelease
```

A host lists the formats it reads, in the order to try them, and the helper decodes each file with the first reader that recognizes it:

```csharp
using Nickelony.Toolkit.Imaging;
using Nickelony.Toolkit.Imaging.Bmp;
using Nickelony.Toolkit.Imaging.Png;

IImageReader[] readers = [PngCodec.Instance, BmpCodec.Instance];

RasterImage image = ImageReaderOperations.Decode(readers, File.ReadAllBytes("texture.bmp"));
RasterImage small = image.Resize(width: 64, height: 64);
```

## Remarks

- **Nothing registers globally.** The host names the formats it reads, and a format with no signature of its own goes last in the list.
- **A decode refuses a large image before it allocates.** `RasterImage.DefaultMaxPixels` bounds each call unless the caller passes a bound of its own, and `RasterImage.MaxSize` bounds each side.
- **`Resize` averages in linear light** on premultiplied alpha, so an edge next to transparent pixels gets no dark fringe.
- **A host with BGRA pixels swaps two channels** with `PixelOperations.SwapRedBlue`.
- **Filters, drawing, color management, animation and metadata stay out.** The group holds file formats only.

The [imaging guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ImagingGuide.md) owns the contracts, the bounds and the rules for untrusted files.

## License

MIT © 2018-2026 Kewin Kupilas.
