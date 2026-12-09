using System.Reflection.PortableExecutable;

namespace Nickelony.Toolkit.NativeIcons;

/// <summary>The headers of a PE image that has an optional header, which a COFF object lacks.</summary>
/// <param name="Headers">
/// The parsed headers. Those that PeHeaderReader returns have offsets, such as PEHeaderStartOffset, that are relative
/// to its window and not to the file; only their section table and data directories describe the file.
/// </param>
/// <param name="Optional">The optional header of the image.</param>
internal readonly record struct PeHeaderSet(PEHeaders Headers, PEHeader Optional);
