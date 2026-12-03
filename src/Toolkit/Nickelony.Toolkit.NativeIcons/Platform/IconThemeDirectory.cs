namespace Nickelony.Toolkit.NativeIcons.Platform;

/// <summary>One size folder of an icon theme, as its <c>index.theme</c> describes it.</summary>
/// <param name="Path">The folder below the theme, such as <c>48x48/apps</c>.</param>
/// <param name="Size">The nominal edge of the icons in the folder.</param>
/// <param name="Scale">The scale factor of the folder; 1 for an ordinary folder.</param>
/// <param name="Type"><c>Fixed</c>, <c>Scalable</c> or <c>Threshold</c>.</param>
/// <param name="MinSize">The smallest edge a <c>Scalable</c> folder serves.</param>
/// <param name="MaxSize">The largest edge a <c>Scalable</c> folder serves.</param>
/// <param name="Threshold">How far from <paramref name="Size"/> a <c>Threshold</c> folder still serves.</param>
internal sealed record IconThemeDirectory(string Path, int Size, int Scale, string Type, int MinSize, int MaxSize, int Threshold)
{
	/// <summary>
	/// Tells whether the folder serves an edge, by the rule of the icon theme specification for its type.
	/// </summary>
	internal bool Matches(int size)
	{
		return Scale == 1
			&& Type switch
			{
				"Fixed" => Size == size,
				"Scalable" => MinSize <= size && size <= MaxSize,
				_ => Size - Threshold <= size && size <= Size + Threshold,
			};
	}

	/// <summary>
	/// Measures how far the folder is from serving an edge, in pixels, by the rule of the specification.
	/// </summary>
	internal int Distance(int size)
	{
		int wanted = size;
		int edge = Size * Scale;

		if (Type == "Fixed")
			return Math.Abs(edge - wanted);

		if (Type == "Scalable")
		{
			return wanted < MinSize * Scale ? (MinSize * Scale) - wanted
				: wanted > MaxSize * Scale ? wanted - (MaxSize * Scale)
				: 0;
		}

		return wanted < (Size - Threshold) * Scale ? (MinSize * Scale) - wanted
			: wanted > (Size + Threshold) * Scale ? wanted - (MaxSize * Scale)
			: 0;
	}
}
