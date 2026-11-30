# Nickelony.Toolkit.Imaging.Psd

**Reads the flattened image of a PSD or PSB file** as an image of 8-bit red, green, blue and alpha pixels, in the [`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.Imaging.Psd.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.Imaging.Psd)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package is plain managed code with no native library, and it references only `Nickelony.Toolkit.Imaging`, which holds the image it reads. It never writes a PSD file, because a flat file would be a lossy export that passes for the format.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.Imaging.Psd --prerelease
```

```csharp
using Nickelony.Toolkit.Imaging;
using Nickelony.Toolkit.Imaging.Psd;

ImageDecodeResult result = PsdDecoder.Decode(File.ReadAllBytes("texture.psd"));

if (result.Outcome is ImageDecodeOutcome.NoFlattenedImage)
    Console.WriteLine("Save the file again in Photoshop with Maximize Compatibility on.");
```

## Remarks

- **The decoder reads the flattened copy and never blends layers.** Photoshop stores a real copy only while Maximize Compatibility is on, and its version info resource says whether the copy is real, so a file whose copy is not returns `NoFlattenedImage`. A file with no version info resource, as other programs write it, is taken to hold a real copy.
- **The color modes grayscale and RGB are read at 8, 16 and 32 bits, and CMYK at 8 and 16**, raw or packed with PackBits, from a PSD or a PSB. The other modes, the ZIP compressions and CMYK at 32 bits return `Unsupported`.
- **The conversions have no color profile.** A 32-bit file stores linear light, which the decoder encodes to sRGB, and CMYK becomes RGB by the stored inks alone.
- **The first channel after the color ones is the alpha only when the file states a negative layer count.** That is how Photoshop marks the transparency of the merged image. Otherwise the extra channels are saved selections or spot channels and the image is opaque. The decoder undoes the white matte of the merged colors. No file that Photoshop wrote has verified this reading yet.
- **A large image is refused from its header.** `Decode(data, options)` returns `TooLarge` with the size of the header for an image of more pixels than `ImageDecodeOptions.MaxPixels` before it allocates any pixel, and a damaged file throws `InvalidDataException`.
- **`PsdDecoder.Instance` is the same decoder as an `IImageDecoder`**, for the list of formats that `ImageDecoderOperations` tries.

The [imaging guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ImagingGuide.md) owns the outcomes, the bounds and the rules for untrusted files.

## License

MIT © 2018-2026 Kewin Kupilas.
