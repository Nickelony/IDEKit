namespace Nickelony.Toolkit.NativeIcons;

/// <summary>Names the entry types of an ICNS file by the image each one holds.</summary>
internal static class IcnsTypeTable
{
	/// <summary>
	/// The types that hold a PNG file, with the pixel size of the image; a size serves two types
	/// when it is also a retina size.
	/// </summary>
	internal static readonly (string Type, int Size)[] PngTypes =
	[
		("icp4", 16),
		("icp5", 32),
		("icp6", 64),
		("ic07", 128),
		("ic08", 256),
		("ic09", 512),
		("ic10", 1024),
		("ic11", 32),
		("ic12", 64),
		("ic13", 256),
		("ic14", 512),
	];

	/// <summary>
	/// The types that hold run-length coded red, green and blue planes, with the pixel size and the type of their mask.
	/// </summary>
	internal static readonly (string Type, int Size, string Mask)[] RgbTypes =
	[
		("is32", 16, "s8mk"),
		("il32", 32, "l8mk"),
		("ih32", 48, "h8mk"),
		("it32", 128, "t8mk"),
	];

	/// <summary>
	/// The types that hold the run-length coded alpha, red, green and blue planes behind an <c>ARGB</c> marker,
	/// with the pixel size.
	/// </summary>
	internal static readonly (string Type, int Size)[] ArgbTypes = [("ic04", 16), ("ic05", 32)];

	/// <summary>
	/// The types whose entries hold an image that this package does not read: one-bit and indexed icons
	/// and the standalone masks.
	/// </summary>
	internal static readonly string[] UnreadableImageTypes =
	[
		"ICON",
		"ICN#",
		"icm#",
		"icm4",
		"icm8",
		"ics#",
		"ics4",
		"ics8",
		"icl4",
		"icl8",
		"ich#",
		"ich4",
		"ich8",
	];

	/// <summary>The pixel sizes that the PNG types cover, smallest first.</summary>
	internal static IReadOnlyList<int> PngSizes { get; } = [.. PngTypes.Select(entry => entry.Size).Distinct().Order()];
}
