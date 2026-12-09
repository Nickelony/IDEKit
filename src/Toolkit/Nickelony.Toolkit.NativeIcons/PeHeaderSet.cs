using System.Reflection.PortableExecutable;

namespace Nickelony.Toolkit.NativeIcons;

/// <summary>The headers of a PE image that has an optional header, which a COFF object lacks.</summary>
/// <param name="Headers">The parsed headers.</param>
/// <param name="Optional">The optional header of the image.</param>
internal readonly record struct PeHeaderSet(PEHeaders Headers, PEHeader Optional);
