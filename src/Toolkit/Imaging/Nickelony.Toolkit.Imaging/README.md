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

A host lists the formats it reads, in the order to try them, and the helper decodes each file with the first decoder that recognizes it:

```csharp
using Nickelony.Toolkit.Imaging;
using Nickelony.Toolkit.Imaging.Bmp;
using Nickelony.Toolkit.Imaging.Png;

IImageDecoder[] decoders = [PngCodec.Instance, BmpCodec.Instance];

ImageDecodeResult result = ImageDecoderOperations.Decode(decoders, File.ReadAllBytes("texture.bmp"));

if (result is { Succeeded: true, Image: { } image })
    File.WriteAllBytes("texture.png", PngCodec.Encode(image.Resize(width: 64, height: 64)));
else
    Console.WriteLine($"{result.Outcome}: {result.Message}");
```

## Remarks

- **Nothing registers globally.** The host names the formats it reads, and a format with no signature of its own goes last in the list.
- **A file that is legal but declined is an outcome.** `ImageDecodeOutcome` tells a file of another format, a form that a decoder does not read, an image above the bounds and a layered document with no flattened image apart, and only a damaged file throws `InvalidDataException`.
- **A file cut short among its pixels is `Incomplete`, never `Succeeded`.** The result holds the part of the image that the file had, and `ImageDecoderOperations.Decode` throws for it instead, for a host that only takes a whole image.
- **A decode refuses a large image before it allocates.** `ImageDecodeOptions.MaxPixels` bounds each call, and `RasterImage.MaxSize` bounds each side.
- **`RasterImage` wraps the memory it is given** and never copies it.
- **`Resize` averages in linear light** on premultiplied alpha, so an edge next to transparent pixels gets no dark fringe.
- **A host with BGRA pixels swaps two channels** with `PixelOperations.SwapRedBlue`.
- **Filters, drawing, color management, animation and metadata stay out.** The group holds file formats only.

The [imaging guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ImagingGuide.md) owns the contracts, the bounds and the rules for untrusted files.

## License

MIT © 2018-2026 Kewin Kupilas.
