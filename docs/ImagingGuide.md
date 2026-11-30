# Imaging guide

The `Nickelony.Toolkit.Imaging` packages read and write image files as an image of 8-bit red, green, blue and alpha
pixels, in managed code on every platform. One package holds the image and the contracts, and each file format is a
package of its own, so a host takes the core and the formats it needs and nothing else. This guide owns the image, the
contracts, the detection of a format, the size bounds, the rules for untrusted files and the scope of the group.

No package references anything outside the group. The formats reference the core alone, and no package bundles them.

## Example

A host lists the formats it reads, in the order to try them, and the helper decodes each file with the first reader that
recognizes it:

```csharp
using Nickelony.Toolkit.Imaging;
using Nickelony.Toolkit.Imaging.Bmp;
using Nickelony.Toolkit.Imaging.Png;

IImageReader[] readers = [PngCodec.Instance, BmpCodec.Instance];

RasterImage image = ImageReaderOperations.Decode(readers, File.ReadAllBytes("texture.bmp"));
RasterImage small = image.Resize(width: 64, height: 64);

File.WriteAllBytes("texture.png", PngCodec.Encode(small));
```

A host that knows the format calls the codec directly, such as `PngCodec.Decode(bytes)`.

## The packages

| Package | Holds |
| --- | --- |
| `Nickelony.Toolkit.Imaging` | `RasterImage` with its `Resize`, the pixel bounds, the contracts `IImageReader` and `IImageCodec`, the helper `ImageReaderOperations` and the pixel conversions of `PixelOperations`. |
| `Nickelony.Toolkit.Imaging.Png` | `PngCodec`: every PNG color type and bit depth, the palette, `tRNS` transparency and Adam7 interlacing on read, with the size readable from the header alone. |
| `Nickelony.Toolkit.Imaging.Bmp` | `BmpCodec`: BMP files and the bare bitmaps of the clipboard format `CF_DIB`. |

Each package keeps one flat namespace, named like the package. The core takes the bare name and each format a suffix, as
every group of this library does.

## The image

`RasterImage` holds a width, a height and the pixels, row by row from the top, four bytes each in the order red, green,
blue, alpha, with straight alpha. A color is a gamma-encoded sRGB value, as the files hold it.

- **A host with BGRA pixels swaps two channels.** `PixelOperations.SwapRedBlue` converts a row in either direction,
  in place or into another span.
- **`Resize` averages in linear light.** A side that shrinks takes the area average of the pixels it covers, weighted by
  the share of each pixel, on premultiplied alpha. A flat color stays flat, a black and white checkerboard becomes the
  middle of linear light (sRGB 188, not 128), and an opaque edge next to transparent pixels keeps its color and gets no
  dark fringe. A side that grows interpolates linearly.

## Two kinds of format

A format is of one of two kinds, and the kind decides what its package does:

- A raster format holds one image, so its package reads and writes it through a codec, an `IImageCodec`: `PngCodec.Decode`
  and `PngCodec.Encode`, and the same pair for each other raster format.
- A document format holds layers, so its package reads only the flattened image, through a reader, an `IImageReader`. It
  never writes, because a flat file would be a lossy export dressed as the real format.

## Finding the format of a file

Detection belongs to the formats, because the core cannot know a format whose package the host did not reference. Each
reader has a test, `CanRead(ReadOnlySpan<byte> data)`, which takes the start of the file or all of it, and states the
fewest bytes it needs in `MinHeaderLength`.

- **The host lists the readers.** `ImageReaderOperations.Find` and `Decode` try them in the order given, and the first
  that recognizes the data decodes it. Nothing registers globally, and nothing scans assemblies.
- **A format with no signature goes last.** Its test accepts the data of other formats by chance, so a list puts it after
  every format that has a signature.
- **A host that reads only the start of a file** reads `ImageReaderOperations.GetMinHeaderLength(readers)` bytes, which is
  enough for every reader of the list to decide.
- **A recognized file can still fail to decode.** `CanRead` reads the header and not the image, and the first reader that
  recognizes the data is the only one asked to decode it.
- **A static call needs no list.** Each codec has static members, and `Instance` is the same codec as an `IImageCodec`
  for the list.

## Sizes and bounds

A texture is untrusted input, so each decode states how large an image it accepts, and a reader checks the header
against the bounds before it allocates any pixel.

| Bound | Value | Where it applies |
| --- | --- | --- |
| `RasterImage.MaxSize` | 16384 pixels | Each side of every image and every decode. |
| `RasterImage.DefaultMaxPixels` | A square of 4096 pixels | The pixels of one decode that gives no bound of its own. |
| `maxPixels` of a `Decode` | The caller's choice | The pixels of that decode, as width times height. |

`MaxSize` is the largest power of two whose square of 4-byte pixels fits in one array, so the bound per side suits
textures and the pixels of each call do the limiting. A host that reads larger textures passes a `maxPixels` of its own,
which never lifts the limit on each side.

## Untrusted files

Each decoder reads a file that a user or a download chose, so it treats every length as a claim.

- **Each length is checked against the bytes left.** A truncated or damaged file throws `InvalidDataException`, and
  no other exception type, including a header that states a size the data cannot fill.
- **A small file cannot claim a large image.** A decoder refuses an image above its pixel bound from the header, and one
  whose size needs more data than the compressed bytes could hold, before it allocates the pixels. An RLE bitmap of up to
  a million pixels is read whatever its coded bytes, and a larger one needs a coded byte for every 128 pixels, so one that
  skips most of its pixels with jumps is refused above that size.
- **A format that stores a palette index checks it.** An index outside the palette throws.
- **The tests sweep hostile values.** Each format's tests set every field of the header to extreme values, cut a file at
  every length, and expect `InvalidDataException` alone. The repository has no coverage-guided fuzzing, so those sweeps
  and the fixtures that other encoders wrote are the evidence.

## PNG

`PngCodec` reads every color type and bit depth, the palette, `tRNS` transparency and Adam7 interlacing, verifies the
chunk checksums, and ignores the chunks of color management, so it takes the values as sRGB. An animated PNG decodes as
its default image. It inflates and unfilters one scanline at a time, so the memory it holds besides the compressed bytes
is the pixels of the result. `ReadSize` reads the width and height from the first 33 bytes.

The encoder writes RGB for an image with no transparent pixel and RGBA otherwise, at eight bits per channel.

## BMP

`BmpCodec` reads the headers of 12, 40, 52, 56, 108 and 124 bytes, which are the OS/2 core header, the info header, its
two extensions and the version 4 and 5 headers, at 1, 4, 8, 16, 24 and 32 bits, bottom-up or top-down, with bit field masks and
the run-length coding RLE4 and RLE8. It refuses the JPEG and PNG compressions with `InvalidDataException`.

- **A pixel that RLE coding never writes is transparent.** A run that reaches past its row, or a jump past the image, is
  clipped, so a damaged file decodes as much as it holds.
- **An alpha mask states the alpha.** A 32-bit bitmap with no masks has a fourth byte that some writers fill with alpha
  and the rest leave zero, so the decoder reads it as alpha where some byte is above zero and takes the bitmap as opaque
  otherwise.
- **The color management fields are ignored.** The values are taken as sRGB.
- **The encoder writes 24 bits for an opaque image.** An image with a transparent pixel is written as 32 bits under a
  version 4 header with an alpha mask, which readers take without a guess.
- **A bare bitmap has no file header.** `DecodeDib` and `EncodeDib` read and write the header, the palette and the rows,
  which is the content of the clipboard format `CF_DIB`. `DecodeDib` tells where the pixel data ends, so a caller that
  stores more after the bitmap finds it there. An icon image stores its AND mask that way, which the
  [shell integration guide](ShellIntegrationGuide.md) describes.

## What the group holds

The group holds file formats and nothing else, so filters, drawing, color management, animation, metadata, a quantizer
and any resampler besides `RasterImage.Resize` stay out. A format joins when a host asks and its package stays small, and
it joins as a codec or as a reader by its kind.

- **JPEG and WEBP stay out for reading and writing alike**, so no package is partly done. Their decoders are large, they
  parse untrusted files where a defect is a security bug, and an image library such as SkiaSharp reads and writes both.
- **GIF and the metafiles stay out** until a host asks.
- **DDS stays out.** Its pixels are the block-compressed formats of a GPU, and a decoder that is managed and runs on
  every platform exists already.

Each package of the group carries what every package of the library carries: a project file, a public API baseline, a
readme, a test project and a consumer for each public type. The group ships at the one version that every package of the
library shares.
