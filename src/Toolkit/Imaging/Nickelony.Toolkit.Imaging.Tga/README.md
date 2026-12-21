# Nickelony.Toolkit.Imaging.Tga

**Reads and writes TGA files** as an image of 8-bit red, green, blue and alpha pixels, in the [`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.Imaging.Tga.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.Imaging.Tga)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package is plain managed code with no native library, and it references only `Nickelony.Toolkit.Imaging`, which holds the image it reads and writes.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.Imaging.Tga --prerelease
```

```csharp
using Nickelony.Toolkit.Imaging;
using Nickelony.Toolkit.Imaging.Tga;

ImageDecodeResult result = TgaCodec.Decode(File.ReadAllBytes("texture.tga"));

if (result is { Succeeded: true, Image: { } image })
    File.WriteAllBytes("copy.tga", TgaCodec.Encode(image, new TgaEncodeOptions { UseRunLengthCoding = true }));
```

## Remarks

- **The decoder reads the image types 1, 2, 3, 9, 10 and 11** at 8 to 32 bits: color-mapped images, true-color images and grayscale images, each uncompressed or run-length coded, from any of the four origins.
- **A descriptor that states alpha bits is trusted in every case.** For a 32-bit image whose descriptor states none, a file with a footer of version 2 and an extension area follows its attributes type: 0, 1 and 2 are opaque, 3 is straight alpha and 4 is premultiplied alpha that the decoder undoes. A file with no footer, as a tool of version 1 writes it, is guessed: opaque when every fourth byte is zero, and otherwise the fourth byte is straight alpha. The guide has the table.
- **A file has no signature at its start.** `CanDecode` accepts the footer of a version 2 file at the end of the data, which only a whole file shows, and otherwise a header that makes sense, so the decoder goes last in a list of formats.
- **A large image is refused from its header.** `Decode(data, options)` returns `TooLarge` with the size of the header for an image of more pixels than `ImageDecodeOptions.MaxPixels` before it allocates any pixel, and a damaged file throws `InvalidDataException`, apart from a file cut short among its pixels, which returns `Incomplete` with the part that it holds.
- **The encoder writes 24 bits for an opaque image and 32 bits otherwise**, with the rows from the top and the footer of the second version. `TgaEncodeOptions.UseRunLengthCoding` codes each row.
- **`TgaCodec.Instance` is the same codec as an `IImageCodec`**, for the list of formats that `ImageDecoderOperations` tries.

The [imaging guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ImagingGuide.md) owns the bounds and the rules for untrusted files.

## License

MIT © 2018-2026 Kewin Kupilas.
