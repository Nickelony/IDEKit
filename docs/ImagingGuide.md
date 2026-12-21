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

if (result is { Succeeded: true, Image: { } image })
    File.WriteAllBytes("texture.png", PngCodec.Encode(image.Resize(width: 64, height: 64)));
else
    Console.WriteLine($"{result.Outcome}: {result.Message}");
```

A host that knows the format calls the codec directly, such as `PngCodec.Decode(data)`, which returns the same result,
except that a file [cut short](#files-that-are-cut-short) among its pixels is `Incomplete` there and throws here.

## The packages

| Package | Holds |
| --- | --- |
| `Nickelony.Toolkit.Imaging` | `RasterImage` with its `Resize`, the contracts `IImageDecoder` and `IImageCodec`, the result and options of a decode, the helper `ImageDecoderOperations` and the pixel conversions of `PixelOperations`. |
| `Nickelony.Toolkit.Imaging.Png` | `PngCodec`: every PNG color type and bit depth, the palette, `tRNS` transparency and Adam7 interlacing on read, with the size readable from the header alone. |
| `Nickelony.Toolkit.Imaging.Bmp` | `BmpCodec`: BMP files and the bare bitmaps of the clipboard format `CF_DIB`. |
| `Nickelony.Toolkit.Imaging.Tga` | `TgaCodec` and `TgaEncodeOptions`: the image types 1, 2, 3, 9, 10 and 11 at 8 to 32 bits from every origin, and the version 2 footer. |
| `Nickelony.Toolkit.Imaging.Pcx` | `PcxCodec`: 8 bits with the palette at the end, and 24 bits in three planes. |
| `Nickelony.Toolkit.Imaging.Psd` | `PsdDecoder`: the flattened image of a PSD or PSB file, which it only reads. |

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
fewest bytes it needs in `MinHeaderBytes`.

- **The host lists the decoders.** `ImageDecoderOperations.Find` and `Decode` try them in the order given, and the first
  that recognizes the data decodes it. Nothing registers globally, and nothing scans assemblies.
- **A format with no signature goes last.** Its test accepts the data of other formats by chance, so a list puts it after
  every format that has a signature. TGA is the one: `TgaCodec.CanDecode` accepts the version 2 footer at the end of
  the data, which only a whole file shows, and otherwise a header that makes sense, so a host that passes the whole file
  gets the stronger test and a host that passes the start gets the weaker one.
- **A host that reads only the start of a file** reads `ImageDecoderOperations.GetMinHeaderBytes(decoders)` bytes, which
  is enough for every decoder of the list to decide.
- **A recognized file can still fail to decode.** `CanDecode` reads the header and not the image, and the first decoder
  that recognizes the data is the only one asked to decode it, so a failed decode never falls through to the next.
- **A static call needs no list.** Each codec has static members, and `Instance` is the same codec as an `IImageCodec`
  for the list.

## How a decode ends

A decode returns an `ImageDecodeResult`, and an `ImageDecodeOutcome` says how it ended. A legal file that the decoder
declines is an outcome, because a host meets it in ordinary use, such as a user who picks a JPEG as a texture. A damaged
file is no outcome: it throws `InvalidDataException`, except a file that is cut short among its pixels, which is
`Incomplete`.

| Outcome | Means | The host tells the user |
| --- | --- | --- |
| `Succeeded` | `Image` holds the pixels. | Nothing. |
| `Unrecognized` | The data is not a file of this format, and `ImageDecoderOperations.Decode` returns it when no listed decoder recognizes the data. | That the file is no image of the formats the host reads. |
| `Unsupported` | The file is of this format in a form the decoder does not read, such as a BMP with JPEG compression. | That the file needs another program to be saved in a supported form. |
| `TooLarge` | A side is longer than `RasterImage.MaxSize` or the pixels exceed `ImageDecodeOptions.MaxPixels`. | The size, which `Width` and `Height` state from the header. |
| `NoFlattenedImage` | A layered document holds no flattened image. | To save the file again with the option that stores one. |
| `Incomplete` | The file is [cut short](#files-that-are-cut-short) after the data before its pixels, and `Image` holds the part that it had. | That the file is damaged and the picture is partial. |

- **`Unknown` is no result.** Its value is zero, so a result that was never filled in reads as no success.
- **`Succeeded` means a whole image.** `HasImage` is also `true` for an `Incomplete` result, so a host that shows a
  partial picture tests `HasImage` and a host that needs the whole image tests `Succeeded`.
- **The set can grow.** A host that switches over the outcome keeps a default branch, because a later release may add an
  outcome for another way that a legal file gives no image.
- **`Message` is for a log.** It is a sentence in English, and a host that shows text to the user words it from the outcome.
- **A host that wants an exception** throws one itself from the result, which keeps the choice in one place.

## Sizes and bounds

A texture is untrusted input, so each decode states how large an image it accepts, and a decoder checks the header
against the bounds before it allocates any pixel.

| Bound | Value | Where it applies |
| --- | --- | --- |
| `RasterImage.MaxSize` | 16384 pixels | Each side of every image and every decode. |
| `ImageDecodeOptions.MaxPixels` | 16,777,216 pixels by default, an image 4096 pixels wide and 4096 high | The pixels of one decode, as width times height. |

`MaxSize` is the largest power of two whose square of 4-byte pixels fits in one array, so the bound per side suits
textures and the pixels of each call do the limiting. A host that reads larger textures sets a `MaxPixels` of its own,
which never lifts the limit on each side.

## Untrusted files

Each decoder reads a file that a user or a download chose, so it treats every length as a claim.

- **Each length is checked against the bytes left.** A damaged file throws `InvalidDataException`, and no other
  exception type, including a header that states a size the data cannot fill. A file
  [cut short](#files-that-are-cut-short) among its pixels is the one exception.
- **A small file cannot claim a large image.** A decoder returns `TooLarge` for an image above its bounds from the header,
  and refuses one whose size needs more data than the compressed bytes could hold, before it allocates the pixels. An RLE
  bitmap of up to a million pixels is read whatever its coded bytes, and a larger one needs a coded byte for every 128
  pixels, so one that skips most of its pixels with jumps is refused above that size. The same holds for the buffer that a
  header sizes on its own: a PCX file states the length of a scanline apart from its width, so the floor and the ratio
  apply to the bytes of the scanlines and not to the pixels.
- **A format that stores a palette index checks it.** An index outside the palette throws.
- **The tests sweep hostile values.** Each format's tests set every field of the header to extreme values, cut a file at
  every length, and expect an outcome or `InvalidDataException` and nothing else. The repository has no coverage-guided
  fuzzing, so those sweeps and the fixtures that other encoders wrote are the evidence.

## Files that are cut short

A decoder that reads a whole header, and the color map or palette before the pixels, keeps the pixels of a file that ends
early. The result is `Incomplete`, never `Succeeded`, with the image and a `Message` that says where the file is cut, so
the host decides whether to show the part or drop it:

```csharp
ImageDecodeResult result = TgaCodec.Decode(data);

if (result.Outcome == ImageDecodeOutcome.Incomplete)
    Console.WriteLine($"Partial picture: {result.Message}");
```

- **`ImageDecoderOperations.Decode` throws for a cut file.** It turns `Incomplete` into `InvalidDataException` with the
  same message, for a host that only takes a whole image. A host that wants the part calls `Find` and then the decoder.
- **The missing pixels are black.** They are transparent where the image has alpha and opaque otherwise, and in a
  run-length coded bitmap they are transparent, as every pixel that its coding skips is.
- **A small file still cannot claim a large image.** The bounds of [untrusted files](#untrusted-files) that refuse a size
  the data cannot honestly fill apply to a cut file too, and an uncompressed TGA or BMP file takes the bound of its
  run-length form, so such a file throws.
- **A cut that loses no pixel is still `Incomplete`.** A PNG file that ends after its image data, or a bitmap whose last
  row lacks only its padding, holds the whole image, and the result says that the file is cut.

| Format | What a cut file keeps |
| --- | --- |
| TGA | Every whole pixel before the cut, in raw data and in run-length packets alike. A file cut inside its footer decodes as a file without one, so it succeeds. |
| BMP | Every whole pixel before the cut. Coded rows of RLE4 or RLE8 keep each pixel written before the command that the cut splits, and coded rows that end between two commands succeed, because the coding may leave pixels unwritten. |
| PCX | Every whole row of a 24-bit file. The 8-bit form keeps its palette after the scanlines, so a cut file has lost its colors and throws. |
| PNG | Every whole scanline that the image data holds. The bytes of a cut chunk are used without its checksum. |
| PSD | Nothing: a cut file throws, because the file stores each channel of the whole image in turn, so a cut leaves no row whole. |

## Options of a format

A format that has choices states them in a sealed record named `{Format}EncodeOptions` or `{Format}DecodeOptions`, with a
static `Default`, and a static overload takes it: `TgaCodec.Encode(image, options)`. The call with no options keeps the
defaults. Options that apply to every format, such as the bounds of a decode, live in the core as `ImageDecodeOptions`.
The codec in a list always uses the defaults. A host that needs a configured codec in a list adds a static
`Create(options)` that returns an `IImageCodec` when it asks for one, and none does today.

## PNG

`PngCodec` reads every color type and bit depth, the palette, `tRNS` transparency and Adam7 interlacing, verifies the
chunk checksums, and ignores the chunks of color management, so it takes the values as sRGB. An animated PNG decodes as
its default image. It inflates and unfilters one scanline at a time, so the memory it holds besides the compressed bytes
is the pixels of the result. A critical chunk that it does not know ends the decode as `Unsupported`. `ReadSize` reads the
width and height from the first 33 bytes, and returns them for a legal file whose size a decode would refuse as `TooLarge`.

The encoder writes RGB for an image with no transparent pixel and RGBA otherwise, at eight bits per channel. A
`PngEncodeOptions` picks one of two modes, which trade the size of the file against the time it takes:

| `PngEncodeMode` | Filters | Deflate level | For |
| --- | --- | --- | --- |
| `Optimal` (the default) | Each row takes the best of the five filters by the sum of its absolute residuals | Optimal | A file that is written once, such as an icon. |
| `Fast` | Every row takes Sub | Fastest | A texture that is written on every save. |

Sub, Up, Average and the cost of a row run on 128-bit vectors, so every processor architecture that the runtime
accelerates gains, and Paeth stays scalar. The set of modes can grow, so a host that switches over `PngEncodeMode` keeps a
default branch. A test checks each against the byte-by-byte form of the PNG specification. On
a 2048 by 2048 opaque image of smooth gradients with a little noise, the measured times on one development machine were
about 430 to 580 ms for `Optimal` and about 85 ms for `Fast`, whose file was 25 percent larger. The deflate level
decides nearly all of that difference, so the vector filters help `Fast` most, and the speed of `Optimal` stays that of
its compressor.

`PngCodec.EncodeBgra` takes pixels in the order blue, green, red, alpha, which a host that holds BGRA buffers passes as
they are, and writes the same file that the RGBA entry writes for the swapped pixels. `PixelOperations.SwapRedBlue` is
vectorized too.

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

## TGA

`TgaCodec` reads the image types 1, 2, 3, 9, 10 and 11, which are color-mapped, true-color and grayscale images, each
uncompressed or run-length coded, at 8, 15, 16, 24 and 32 bits, from any of the four origins. A run-length packet may
cross a row, and a last packet is cut at the end of the image. A color map has entries of 15, 16, 24 or 32 bits, and it may
start at any entry. A header with an image type or a depth that this decoder does not read ends as `Unsupported` when
`CanDecode` accepts it, which a whole file with the footer always does and any other data does only if the header passes
its weak test. Data that fails the test is `Unrecognized`, because a file with no signature cannot be told from other data.

- **A descriptor that states alpha bits is trusted in every case.** For a 32-bit image whose descriptor states none, the
  alpha depends on what the file says about itself:

  | The file | Alpha |
  | --- | --- |
  | A footer of version 2 and an extension area with the attributes type 0 or 1 (none, undefined and ignorable) | Opaque, whatever the fourth byte holds. |
  | The same with the type 2 (undefined, to keep) | The descriptor decides, so opaque. |
  | The same with the type 3 | Straight alpha, read from the fourth byte. |
  | The same with the type 4 | Premultiplied alpha, which the decoder undoes: each color is divided by the alpha, and a pixel of no alpha has no color. |
  | A footer with no usable extension area | The descriptor decides, so opaque. |
  | No footer, which is how a tool of version 1 writes | A guess: opaque when every fourth byte is zero, and otherwise the fourth byte is straight alpha. |

  The footer is read only when the decoder gets the whole file, and the rest of the extension and developer areas is
  ignored. The guess exists because a tool of version 1 writes 0 in the descriptor and valid alpha in the pixels, and a
  writer that leaves the fourth byte at zero for an opaque pixel gives the same result as the descriptor. No file from a
  real program has checked this reading: parity with the old reader of the level editor needs the owner's corpus.
- **The interleave bits of the descriptor are ignored.** The first version of the format defined them, no program writes
  them, and an interleaved file decodes with its rows misplaced instead of ending as `Unsupported`.
- **The encoder writes 24 bits for an opaque image and 32 bits with eight alpha bits otherwise**, from the top left, with
  the footer. `TgaEncodeOptions.UseRunLengthCoding` codes each row, so a packet never crosses a row, and the file is
  smaller for an image of flat areas.

The tests cover each image type, every origin and the files with and without the footer, over pixels that the tests
generate. A host that loads the files of a game through another TGA reader today needs a corpus of real files to check
the parity, and the repository carries none.

## PCX

`PcxCodec` reads the run-length coded forms that pictures use: 8 bits to a pixel with the palette of 256 colors in the
last 769 bytes of the file, and 24 bits in three planes. The forms with 1, 2 and 4 bits and with four planes return
`Unsupported`. A file has no alpha, so every decoded pixel is opaque, and the encoder drops the alpha of a pixel and
keeps its color. The encoder writes 8 bits with a palette when the image has at most 256 colors and 24 bits otherwise.

## PSD

`PsdDecoder` reads the flattened image of a PSD or PSB file, and never writes one. It never blends layers either.
Photoshop stores a real flattened copy only while Maximize Compatibility is on, and its version info resource (1057) says
whether the copy is real. A file whose copy is not real ends as `NoFlattenedImage`, and the host tells the user to save
the file again with Maximize Compatibility on. A file with no version info resource, as other programs write it, is taken
to hold a real copy.

- **The color modes grayscale and RGB are read at 8, 16 and 32 bits, and CMYK at 8 and 16**, raw or packed with
  PackBits, in a PSD or a PSB. Other modes, the ZIP compressions, CMYK at 32 bits and other depths return `Unsupported`.
- **The first channel after the color ones is the alpha only when the layer count is negative.** Photoshop marks the
  channel that holds the transparency of the merged image with a negative count at the start of the layer info, or, at 16
  and 32 bits, at the start of the `Lr16` or `Lr32` block that follows an empty layer info. With a positive count, or no
  layers, the extra channels are saved selections and spot channels, and the image is opaque. The channels after the
  first extra one are ignored. A layer section that is malformed in the bytes that this reads gives an opaque image and no
  error, because the pixels do not depend on it.
- **The merged colors of a file with transparency are matted against white, and the decoder undoes the matte.** Each
  color is the stored value minus the white that shows through, divided by the alpha, clamped, and a pixel of no alpha
  has no color. The arithmetic runs at the stored precision (8 and 16 bits, and the linear light of 32 bits) and rounds
  to 8 bits once, so a low alpha at 16 bits keeps its color. No file that Photoshop wrote has verified the negative
  count or the matte: the tests use files that are written byte by byte from the specification.
- **The resource walk reads the blocks that Photoshop and the programs of its family write.** A block signed `8BIM`,
  `MeSa`, `AgHg`, `PHUT` or `DCSR` is skipped by its length, so a version info after one is found. Any other signature
  ends the walk, and a file whose version info lies behind it is taken to hold a real copy.
- **The conversions use no color profile.** A 32-bit file stores linear light, which the decoder encodes to sRGB. CMYK
  is stored inverted by Photoshop, and the decoder converts it to RGB by the inks alone, which differs from Photoshop's
  profile conversion.

## What the group holds

The group holds file formats and nothing else, so filters, drawing, color management, animation, metadata, a quantizer
and any resampler besides `RasterImage.Resize` stay out. A format joins when a host asks and its package stays small, and
it joins as a codec or as a decoder by its kind.

- **JPEG and WEBP stay out for decoding and encoding alike**, so no package is partly done. Their decoders are large, they
  parse untrusted files where a defect is a security bug, and an image library such as SkiaSharp handles both.
- **GIF and the metafiles stay out** until a host asks.
- **DDS stays out.** Its pixels are the block-compressed formats of a GPU, and a decoder that is managed and runs on
  every platform exists already.

The group is not a kit of its own. `Toolkit` is a family of packages that a host takes one at a time, and a kit would
cost a repository, a pipeline and a release line for no gain. The scope above keeps the name from drifting toward a
general imaging library, and no package bundles the formats, because a bundle makes every host take every format. If one
is ever made, its name is `Nickelony.Toolkit.Imaging.All`.

Each package of the group carries what every package of the library carries: a project file, a public API baseline, a
readme, a test project and a consumer for each public type. The group ships at the one version that every package of the
library shares.

Other ecosystems split image formats the same way: the Java ImageIO plug-ins of TwelveMonkeys ship one artifact per
format, Go registers `image/png` and `x/image/bmp` with a shared `image.Decode`, and the Rust crate `image` combines one
crate per format. The core here has no registry, and the host lists the decoders it uses instead.
