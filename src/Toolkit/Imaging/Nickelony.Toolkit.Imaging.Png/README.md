# Nickelony.Toolkit.Imaging.Png

**Reads and writes PNG files** as an image of 8-bit red, green, blue and alpha pixels, in the [`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.Imaging.Png.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.Imaging.Png)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package is plain managed code with no native library, and it references only `Nickelony.Toolkit.Imaging`, which holds the image it reads and writes.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.Imaging.Png --prerelease
```

```csharp
using Nickelony.Toolkit.Imaging;
using Nickelony.Toolkit.Imaging.Png;

RasterImage image = PngCodec.Decode(File.ReadAllBytes("texture.png"));

File.WriteAllBytes("small.png", PngCodec.Encode(image.Resize(width: 64, height: 64)));
```

## Remarks

- **The decoder reads every layout.** It handles each color type and bit depth, the palette, `tRNS` transparency and Adam7 interlacing, verifies the chunk checksums, and ignores the color management chunks, so it takes the values as sRGB.
- **A large image is refused from its header.** `Decode(bytes, maxPixels)` throws `InvalidDataException` for an image of more pixels than the bound before it allocates any pixel, and `Decode(bytes)` bounds it by `RasterImage.DefaultMaxPixels`.
- **The size needs no decode.** `PngCodec.ReadSize` reads the width and height from the first 33 bytes.
- **The encoder writes eight bits per channel**: RGB for an image with no transparent pixel, and RGBA otherwise.
- **`PngCodec.Instance` is the same codec as an `IImageCodec`**, for the list of formats that `ImageReaderOperations` tries.

The [imaging guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ImagingGuide.md) owns the bounds and the rules for untrusted files.

## License

MIT © 2018-2026 Kewin Kupilas.
