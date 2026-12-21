# Nickelony.Toolkit.Imaging.Bmp

**Reads and writes BMP files and bare bitmaps** as an image of 8-bit red, green, blue and alpha pixels, in the [`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.Imaging.Bmp.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.Imaging.Bmp)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package is plain managed code with no native library, and it references only `Nickelony.Toolkit.Imaging`, which holds the image it reads and writes.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.Imaging.Bmp --prerelease
```

```csharp
using Nickelony.Toolkit.Imaging;
using Nickelony.Toolkit.Imaging.Bmp;

ImageDecodeResult result = BmpCodec.Decode(File.ReadAllBytes("texture.bmp"));

if (result is { Succeeded: true, Image: { } image })
    File.WriteAllBytes("copy.bmp", BmpCodec.Encode(image));
```

## Remarks

- **The decoder reads the headers of 12, 40, 52, 56, 108 and 124 bytes** at 1, 4, 8, 16, 24 and 32 bits, bottom-up or top-down, with bit field masks and the run-length coding RLE4 and RLE8. It returns `Unsupported` for the JPEG and PNG compressions.
- **A large image is refused from its header.** `Decode(data, options)` returns `TooLarge` with the size of the header for an image of more pixels than `ImageDecodeOptions.MaxPixels` before it allocates any pixel, and a damaged file throws `InvalidDataException`, apart from a file cut short among its pixels, which returns `Incomplete` with the part that it holds.
- **Alpha follows the alpha mask.** A 32-bit bitmap with no masks reads as alpha where some alpha byte is above zero and as opaque otherwise, and a pixel that RLE coding never writes is transparent.
- **The encoder writes 24 bits for an opaque image** and 32 bits otherwise, under a version 4 header whose alpha mask makes the transparency explicit.
- **A bare bitmap has no file header.** `DecodeDib` and `EncodeDib` read and write the content of the clipboard format `CF_DIB`, and `DecodeDib` tells where the pixel data ends.
- **`BmpCodec.Instance` is the same codec as an `IImageCodec`**, for the list of formats that `ImageDecoderOperations` tries.

The [imaging guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ImagingGuide.md) owns the bounds and the rules for untrusted files.

## License

MIT © 2018-2026 Kewin Kupilas.
