using System.Text.RegularExpressions;

namespace Nickelony.Toolkit.Tasks;

/// <summary>
/// A <see cref="ProblemPattern"/> whose group references were checked against its regular expression and turned
/// into group numbers.
/// </summary>
internal sealed class ResolvedProblemPattern
{
	internal const int FileField = 0;
	internal const int LineField = 1;
	internal const int ColumnField = 2;
	internal const int EndLineField = 3;
	internal const int EndColumnField = 4;
	internal const int SeverityField = 5;
	internal const int CodeField = 6;
	internal const int MessageField = 7;
	internal const int FieldCount = 8;

	private static readonly string[] s_defaultNames = ["file", "line", "column", "endLine", "endColumn", "severity", "code", "message"];

	private readonly int[] _groups;

	private ResolvedProblemPattern(Regex regex, bool isLoop, int[] groups)
	{
		Regex = regex;
		IsLoop = isLoop;

		_groups = groups;
	}

	internal Regex Regex { get; }

	internal bool IsLoop { get; }

	/// <summary>The number of the group that holds a field, or <c>-1</c> when the pattern has none for it.</summary>
	internal int GroupOf(int field) => _groups[field];

	internal bool HasMessage => _groups[MessageField] >= 0;

	/// <summary>
	/// Checks the group references of a pattern against its regular expression and turns them into group numbers.
	/// </summary>
	/// <exception cref="ArgumentException">
	/// A group reference names a group that the regular expression lacks.
	/// </exception>
	internal static ResolvedProblemPattern Resolve(ProblemPattern pattern)
	{
		string?[] references =
		[
			pattern.FileGroup,
			pattern.LineGroup,
			pattern.ColumnGroup,
			pattern.EndLineGroup,
			pattern.EndColumnGroup,
			pattern.SeverityGroup,
			pattern.CodeGroup,
			pattern.MessageGroup,
		];

		int[] groups = new int[FieldCount];

		for (int field = 0; field < FieldCount; field++)
		{
			if (references[field] is not { } reference)
			{
				groups[field] = pattern.Regex.GroupNumberFromName(s_defaultNames[field]);
				continue;
			}

			groups[field] = pattern.Regex.GroupNumberFromName(reference);

			if (groups[field] < 0)
			{
				throw new ArgumentException(
					$"The regular expression has no group '{reference}' for the {s_defaultNames[field]} of a problem.",
					nameof(pattern)
				);
			}
		}

		return new ResolvedProblemPattern(pattern.Regex, pattern.IsLoop, groups);
	}
}
