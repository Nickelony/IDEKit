# Nickelony.Toolkit.Imaging.Pcx

**Reads and writes PCX files** as an image of 8-bit red, green, blue and alpha pixels, in the [`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.Imaging.Pcx.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.Imaging.Pcx)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package is plain managed code with no native library, and it references only `Nickelony.Toolkit.Imaging`, which holds the image it reads and writes.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.Imaging.Pcx --prerelease
```

```csharp
using Nickelony.Toolkit.Imaging;
using Nickelony.Toolkit.Imaging.Pcx;

ImageDecodeResult result = PcxCodec.Decode(File.ReadAllBytes("picture.pcx"));

if (result is { Succeeded: true, Image: { } image })
    File.WriteAllBytes("copy.pcx", PcxCodec.Encode(image));
```

## Remarks

- **The decoder reads the two forms that pictures use**: 8 bits to a pixel with the palette of 256 colors in the last 769 bytes of the file, and 24 bits in three planes, both run-length coded. The forms with 1, 2 and 4 bits and with four planes return `Unsupported`.
- **A large image is refused from its header.** `Decode(data, options)` returns `TooLarge` with the size of the header for an image of more pixels than `ImageDecodeOptions.MaxPixels` before it allocates any pixel, and a damaged file throws `InvalidDataException`, apart from a 24-bit file cut short among its scanlines, which returns `Incomplete` with the whole rows that it holds.
- **The encoder picks the form.** An image of at most 256 colors is written at 8 bits with its palette, and any other at 24 bits.
- **The format has no alpha.** The encoder drops the alpha of a pixel and keeps its color, and every decoded pixel is opaque.
- **`PcxCodec.Instance` is the same codec as an `IImageCodec`**, for the list of formats that `ImageDecoderOperations` tries.

The [imaging guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ImagingGuide.md) owns the bounds and the rules for untrusted files.

## License

MIT © 2018-2026 Kewin Kupilas.
