namespace Nickelony.Toolkit.NativeIcons;

/// <summary>
/// The images that <see cref="IcnsCodec.Decode"/> read from an ICNS file, and the entries it could not read.
/// </summary>
/// <param name="Images">One PNG-stored image for each pixel size the file holds, smallest first.</param>
/// <param name="SkippedTypes">
/// The four-letter types of the entries that hold an image this package does not read, such as a JPEG 2000 image
/// or a one-bit icon; each type is listed once, in the order of the file.
/// </param>
public sealed record IcnsDecodeResult(IconImageSet Images, IReadOnlyList<string> SkippedTypes);
