using System.Text;
using Nickelony.CodeKit.Editor.Scanning;

namespace Nickelony.Benchmarks;

/// <summary>Builds the documents the benchmarks run over, so every class measures the same shapes.</summary>
internal static class Workloads
{
	/// <summary>The line the plain documents repeat.</summary>
	internal const string PlainLine = "local value = compute(index, offset) + 1";

	/// <summary>C-style comments with the string forms the scanner tells apart from comment delimiters.</summary>
	internal static CommentSyntax CStyleSyntax { get; } =
		new(
			"//",
			new BlockCommentSyntax("/*", "*/"),
			StringLiteralStyles.DoubleQuoted | StringLiteralStyles.TripleDoubleQuoted | StringLiteralStyles.VerbatimDoubleQuoted
		);

	/// <summary>
	/// A document of <paramref name="lineCount"/> lines separated by <paramref name="terminator"/>,
	/// without a trailing terminator.
	/// </summary>
	internal static string Plain(int lineCount, string terminator = "\n")
	{
		var builder = new StringBuilder(lineCount * (PlainLine.Length + terminator.Length));

		for (int index = 0; index < lineCount; index++)
		{
			if (index > 0)
				builder.Append(terminator);

			builder.Append(PlainLine);
		}

		return builder.ToString();
	}

	/// <summary>
	/// Source-like text whose lines carry a nested leading indentation, a comment now and then, and trailing blanks
	/// on some lines.
	/// </summary>
	internal static string Indented(int lineCount, string indentUnit)
	{
		var builder = new StringBuilder(lineCount * 48);

		for (int index = 0; index < lineCount; index++)
		{
			int depth = index % 6;

			for (int level = 0; level < depth; level++)
				builder.Append(indentUnit);

			builder.Append("call(argument").Append(index).Append(", other); ");

			if (index % 7 == 0)
				builder.Append("// note ").Append(index);

			if (index % 5 == 0)
				builder.Append("   ");

			builder.Append('\n');
		}

		return builder.ToString();
	}

	/// <summary>The lines of <paramref name="text"/> without terminators.</summary>
	internal static string[] Lines(string text) => text.Split('\n');

	/// <summary>Replaces the line at <paramref name="lineIndex"/> and returns the changed lines.</summary>
	internal static string[] WithLineChanged(string[] lines, int lineIndex)
	{
		string[] changed = [.. lines];
		changed[lineIndex] += " -- edited";

		return changed;
	}
}
