using System.Runtime.InteropServices;

namespace Nickelony.Toolkit.FuzzyMatching;

/// <summary>Turns the ascending matched positions of a text into the runs that a host highlights.</summary>
internal static class MatchRangeConversion
{
	/// <summary>Merges consecutive positions into ranges.</summary>
	/// <param name="positions">The matched positions, ascending and distinct.</param>
	/// <returns>The ranges, one per run of consecutive positions; empty when there are no positions.</returns>
	internal static MatchRange[] ToRanges(List<int> positions) => ToRanges(CollectionsMarshal.AsSpan(positions));

	/// <summary>Merges consecutive positions into ranges.</summary>
	/// <param name="positions">The matched positions, ascending and distinct.</param>
	/// <returns>The ranges, one per run of consecutive positions; empty when there are no positions.</returns>
	internal static MatchRange[] ToRanges(ReadOnlySpan<int> positions)
	{
		if (positions.Length == 0)
			return [];

		var ranges = new List<MatchRange>();

		int start = positions[0];
		int length = 1;

		for (int index = 1; index < positions.Length; index++)
		{
			if (positions[index] == start + length)
			{
				length++;
				continue;
			}

			ranges.Add(new MatchRange(start, length));

			start = positions[index];
			length = 1;
		}

		ranges.Add(new MatchRange(start, length));
		return [.. ranges];
	}
}
