namespace Nickelony.Toolkit.TextDiff;

/// <summary>
/// Maps lines to integer keys so that two lines are equal under a comparison mode exactly when their keys are equal.
/// </summary>
/// <remarks>
/// The matcher compares integers, so a line is normalized and hashed once, and not again at every comparison
/// of the search.
/// </remarks>
internal sealed class LineKeyTable(LineComparisonMode mode)
{
	private readonly Dictionary<string, int> _keys = new(StringComparer.Ordinal);

	/// <summary>Returns the key of each line, in order.</summary>
	internal int[] Intern(IReadOnlyList<string> lines)
	{
		int[] result = new int[lines.Count];

		for (int index = 0; index < result.Length; index++)
			result[index] = Intern(lines[index]);

		return result;
	}

	/// <summary>Returns the key of <paramref name="line"/>.</summary>
	internal int Intern(string line)
	{
		string normalized = Normalize(line, mode);

		if (!_keys.TryGetValue(normalized, out int key))
		{
			key = _keys.Count;
			_keys.Add(normalized, key);
		}

		return key;
	}

	// Whether a line ends in a terminator stays part of its key in every mode. A line that ends the text without one is not the same line
	// as one that has it, because a stage or a revert that swapped them would join the line to the one that follows.
	private static string Normalize(string line, LineComparisonMode mode)
	{
		string content = mode switch
		{
			LineComparisonMode.Exact => line,
			LineComparisonMode.IgnoreLineTerminators => line.TrimEnd('\r', '\n'),
			LineComparisonMode.IgnoreTrailingWhitespace => line.TrimEnd(),
			LineComparisonMode.IgnoreSurroundingWhitespace => line.Trim(),
			_ => RemoveWhitespace(line),
		};

		bool hasTerminator = line.Length > 0 && line[^1] is '\n' or '\r';

		return mode != LineComparisonMode.Exact && hasTerminator ? content + "\n" : content;
	}

	private static string RemoveWhitespace(string line)
	{
		int whitespaceCount = 0;

		foreach (char character in line)
		{
			if (char.IsWhiteSpace(character))
				whitespaceCount++;
		}

		if (whitespaceCount == 0)
			return line;

		return string.Create(
			line.Length - whitespaceCount,
			line,

			static (buffer, source) =>
			{
				int length = 0;

				foreach (char character in source)
				{
					if (!char.IsWhiteSpace(character))
						buffer[length++] = character;
				}
			}
		);
	}
}
