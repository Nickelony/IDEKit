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

ImageDecodeResult result = PngCodec.Decode(File.ReadAllBytes("texture.png"));

if (result is { Succeeded: true, Image: { } image })
    File.WriteAllBytes("small.png", PngCodec.Encode(image.Resize(width: 64, height: 64)));
```

## Remarks

- **The decoder reads every layout.** It handles each color type and bit depth, the palette, `tRNS` transparency and Adam7 interlacing, verifies the chunk checksums, and ignores the color management chunks, so it takes the values as sRGB.
- **A large image is refused from its header.** `Decode(data, options)` returns `TooLarge` with the size of the header for an image of more pixels than `ImageDecodeOptions.MaxPixels` before it allocates any pixel, and a damaged file throws `InvalidDataException`, apart from a file cut short inside or after its image data, which returns `Incomplete` with the part that it holds.
- **The size needs no decode.** `PngCodec.ReadSize` reads the width and height from the first 33 bytes.
- **The encoder writes eight bits per channel**: RGB for an image with no transparent pixel, and RGBA otherwise.
- **The encoder has two modes.** `PngEncodeMode.Optimal`, the default, tries the five row filters and deflates at the optimal level, and `PngEncodeMode.Fast` filters every row with Sub and deflates at the fastest level, which writes a file about a quarter larger in about a fifth of the time. `PngCodec.Encode(image, options)` takes a `PngEncodeOptions`.
- **A host with BGRA pixels spares the swap.** `PngCodec.EncodeBgra` takes pixels in the order blue, green, red, alpha and writes the same file as the RGBA entry would.
- **`PngCodec.Instance` is the same codec as an `IImageCodec`**, for the list of formats that `ImageDecoderOperations` tries.

The [imaging guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ImagingGuide.md) owns the bounds and the rules for untrusted files.

## License

MIT © 2018-2026 Kewin Kupilas.
