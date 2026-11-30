# Imaging guide

The `Nickelony.Toolkit.Imaging` packages read and write image files as an image of 8-bit red, green, blue and alpha
pixels, in managed code on every platform. One package holds the image and the contracts, and each file format is a
package of its own, so a host takes the core and the formats it needs and nothing else. This guide owns the image, the
contracts, the detection of a format, the outcome of a decode, the size bounds, the rules for untrusted files, the
options of a format and the scope of the group.

No package references anything outside the group. The formats reference the core alone, and no package bundles them.

## Example

A host lists the formats it reads, in the order to try them, and the helper decodes each file with the first decoder that
recognizes it:

```csharp
using Nickelony.Toolkit.Imaging;
using Nickelony.Toolkit.Imaging.Bmp;
using Nickelony.Toolkit.Imaging.Png;

IImageDecoder[] decoders = [PngCodec.Instance, BmpCodec.Instance];

ImageDecodeResult result = ImageDecoderOperations.Decode(decoders, File.ReadAllBytes("texture.bmp"));

if (result.Image is { } image)
    File.WriteAllBytes("texture.png", PngCodec.Encode(image.Resize(width: 64, height: 64)));
else
    Console.WriteLine($"{result.Outcome}: {result.Detail}");
```

A host that knows the format calls the codec directly, such as `PngCodec.Decode(data)`, which returns the same result.

## The packages

| Package | Holds |
| --- | --- |
| `Nickelony.Toolkit.Imaging` | `RasterImage` with its `Resize`, the contracts `IImageDecoder` and `IImageCodec`, the result and options of a decode, the helper `ImageDecoderOperations` and the pixel conversions of `PixelOperations`. |
| `Nickelony.Toolkit.Imaging.Png` | `PngCodec`: every PNG color type and bit depth, the palette, `tRNS` transparency and Adam7 interlacing on read, with the size readable from the header alone. |
| `Nickelony.Toolkit.Imaging.Bmp` | `BmpCodec`: BMP files and the bare bitmaps of the clipboard format `CF_DIB`. |

Each package keeps one flat namespace, named like the package. The core takes the bare name and each format a suffix, as
every group of this library does.

## The image

`RasterImage` holds a width, a height and the pixels, row by row from the top, four bytes each in the order red, green,
blue, alpha, with straight alpha. A color is a gamma-encoded sRGB value, as the files hold it.

- **The image wraps the memory it is given.** The constructor never copies the pixels, so a caller that changes that
  memory afterwards changes the image, and a host that holds RGBA pixels wraps its buffer with no copy.
- **A host with BGRA pixels swaps two channels.** `PixelOperations.SwapRedBlue` converts a row in either direction,
  in place or into another span.
- **`Resize` averages in linear light.** A side that shrinks takes the area average of the pixels it covers, weighted by
  the share of each pixel, on premultiplied alpha. A flat color stays flat, a black and white checkerboard becomes the
  middle of linear light (sRGB 188, not 128), and an opaque edge next to transparent pixels keeps its color and gets no
  dark fringe. A side that grows interpolates linearly.

## Two kinds of format

A format is of one of two kinds, and the kind decides what its package does:

- A raster format holds one image, so its package decodes and encodes it through a codec, an `IImageCodec`:
  `PngCodec.Decode` and `PngCodec.Encode`, and the same pair for each other raster format.
- A document format holds layers, so its package decodes only the flattened image, through a decoder, an
  `IImageDecoder`. It never encodes, because a flat file would be a lossy export dressed as the real format.

## Finding the format of a file

Detection belongs to the formats, because the core cannot know a format whose package the host did not reference. Each
decoder has a test, `CanDecode(ReadOnlySpan<byte> data)`, which takes the start of the file or all of it, and states the
fewest bytes it needs in `MinHeaderLength`.

- **The host lists the decoders.** `ImageDecoderOperations.Find` and `Decode` try them in the order given, and the first
  that recognizes the data decodes it. Nothing registers globally, and nothing scans assemblies.
- **A format with no signature goes last.** Its test accepts the data of other formats by chance, so a list puts it after
  every format that has a signature.
- **A host that reads only the start of a file** reads `ImageDecoderOperations.GetMinHeaderLength(decoders)` bytes, which
  is enough for every decoder of the list to decide.
- **A recognized file can still fail to decode.** `CanDecode` reads the header and not the image, and the first decoder
  that recognizes the data is the only one asked to decode it, so a failed decode never falls through to the next.
- **A static call needs no list.** Each codec has static members, and `Instance` is the same codec as an `IImageCodec`
  for the list.

## How a decode ends

A decode returns an `ImageDecodeResult`, and an `ImageDecodeOutcome` says how it ended. A legal file that the decoder
declines is an outcome, because a host meets it in ordinary use, such as a user who picks a JPEG as a texture. A damaged
file is no outcome: it throws `InvalidDataException`.

| Outcome | Means | The host tells the user |
| --- | --- | --- |
| `Succeeded` | `Image` holds the pixels. | Nothing. |
| `Unrecognized` | The data is not a file of this format, and `ImageDecoderOperations.Decode` returns it when no listed decoder recognizes the data. | That the file is no image of the formats the host reads. |
| `Unsupported` | The file is of this format in a form the decoder does not read, such as a BMP with JPEG compression. | That the file needs another program to be saved in a supported form. |
| `TooLarge` | A side is longer than `RasterImage.MaxSize` or the pixels exceed `ImageDecodeOptions.MaxPixels`. | The size, which `Width` and `Height` state from the header. |
| `NoFlattenedImage` | A layered document holds no flattened image. | To save the file again with the option that stores one. |

- **`Unknown` is no result.** Its value is zero, so a result that was never filled in reads as no success.
- **The set can grow.** A host that switches over the outcome keeps a default branch, because a later release may add an
  outcome for another way that a legal file gives no image.
- **`Detail` is for a log.** It is a sentence in English, and a host that shows text to the user words it from the outcome.
- **A host that wants an exception** throws one itself from the result, which keeps the choice in one place.

## Sizes and bounds

A texture is untrusted input, so each decode states how large an image it accepts, and a decoder checks the header
against the bounds before it allocates any pixel.

| Bound | Value | Where it applies |
| --- | --- | --- |
| `RasterImage.MaxSize` | 16384 pixels | Each side of every image and every decode. |
| `ImageDecodeOptions.MaxPixels` | A square of 4096 pixels by default | The pixels of one decode, as width times height. |

`MaxSize` is the largest power of two whose square of 4-byte pixels fits in one array, so the bound per side suits
textures and the pixels of each call do the limiting. A host that reads larger textures sets a `MaxPixels` of its own,
which never lifts the limit on each side.

## Untrusted files

Each decoder reads a file that a user or a download chose, so it treats every length as a claim.

- **Each length is checked against the bytes left.** A truncated or damaged file throws `InvalidDataException`, and
  no other exception type, including a header that states a size the data cannot fill.
- **A small file cannot claim a large image.** A decoder returns `TooLarge` for an image above its bounds from the header,
  and refuses one whose size needs more data than the compressed bytes could hold, before it allocates the pixels. An RLE
  bitmap of up to a million pixels is read whatever its coded bytes, and a larger one needs a coded byte for every 128
  pixels, so one that skips most of its pixels with jumps is refused above that size.
- **A format that stores a palette index checks it.** An index outside the palette throws.
- **The tests sweep hostile values.** Each format's tests set every field of the header to extreme values, cut a file at
  every length, and expect an outcome or `InvalidDataException` and nothing else. The repository has no coverage-guided
  fuzzing, so those sweeps and the fixtures that other encoders wrote are the evidence.

## Options of a format

A format that has choices states them in a sealed record named `{Format}EncodeOptions` or `{Format}DecodeOptions`, with a
static `Default`, and a static overload takes it: `TgaCodec.Encode(image, options)`. The call with no options keeps the
defaults. Options that apply to every format, such as the bounds of a decode, live in the core as `ImageDecodeOptions`.
A host that needs a configured codec in its list gets a static `Create(options)` that returns an `IImageCodec`, which a
package adds when a host asks.

## PNG

`PngCodec` reads every color type and bit depth, the palette, `tRNS` transparency and Adam7 interlacing, verifies the
chunk checksums, and ignores the chunks of color management, so it takes the values as sRGB. An animated PNG decodes as
its default image. It inflates and unfilters one scanline at a time, so the memory it holds besides the compressed bytes
is the pixels of the result. A critical chunk that it does not know ends the decode as `Unsupported`. `ReadSize` reads the
width and height from the first 33 bytes.

The encoder writes RGB for an image with no transparent pixel and RGBA otherwise, at eight bits per channel.

## BMP

`BmpCodec` reads the headers of 12, 40, 52, 56, 108 and 124 bytes, which are the OS/2 core header, the info header, its
two extensions and the version 4 and 5 headers, at 1, 4, 8, 16, 24 and 32 bits, bottom-up or top-down, with bit field masks and
the run-length coding RLE4 and RLE8. It returns `Unsupported` for the JPEG and PNG compressions.

- **A pixel that RLE coding never writes is transparent.** A run that reaches past its row, or a jump past the image, is
  clipped, so a damaged file decodes as much as it holds.
- **An alpha mask states the alpha.** A 32-bit bitmap with no masks has a fourth byte that some writers fill with alpha
  and the rest leave zero, so the decoder reads it as alpha where some byte is above zero and takes the bitmap as opaque
  otherwise.
- **The color management fields are ignored.** The values are taken as sRGB.
- **The encoder writes 24 bits for an opaque image.** An image with a transparent pixel is written as 32 bits under a
  version 4 header with an alpha mask. The Windows Imaging Component, which WPF and the Windows shell decode with, reads
  that alpha, and a test of the package pins it.
- **A bare bitmap has no file header.** `DecodeDib` and `EncodeDib` decode and encode the header, the palette and the
  rows, which is the content of the clipboard format `CF_DIB`. `DecodeDib` tells where the pixel data ends, so a caller
  that stores more after the bitmap finds it there. An icon image stores its AND mask that way, which the
  [shell integration guide](ShellIntegrationGuide.md) describes.

## What the group holds

The group holds file formats and nothing else, so filters, drawing, color management, animation, metadata, a quantizer
and any resampler besides `RasterImage.Resize` stay out. A format joins when a host asks and its package stays small, and
it joins as a codec or as a decoder by its kind.

- **JPEG and WEBP stay out for decoding and encoding alike**, so no package is partly done. Their decoders are large, they
  parse untrusted files where a defect is a security bug, and an image library such as SkiaSharp handles both.
- **GIF and the metafiles stay out** until a host asks.
- **DDS stays out.** Its pixels are the block-compressed formats of a GPU, and a decoder that is managed and runs on
  every platform exists already.

Each package of the group carries what every package of the library carries: a project file, a public API baseline, a
readme, a test project and a consumer for each public type. The group ships at the one version that every package of the
library shares.
