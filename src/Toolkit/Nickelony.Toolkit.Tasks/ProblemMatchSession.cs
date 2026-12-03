using System.Globalization;
using System.Text.RegularExpressions;

namespace Nickelony.Toolkit.Tasks;

/// <summary>
/// Reads the lines of one run of a tool, in order, and returns the problems that a matcher finds in them.
/// </summary>
/// <remarks>
/// <para>
/// A session keeps what the patterns of its matcher have read between two lines, such as the file
/// name of a multi-line sequence, so one session serves one run and one stream of lines. The session is not safe
/// for several threads.
/// </para>
/// <para>
/// A sequence of patterns matches on consecutive lines. A line that does not match the pattern that the sequence
/// expects ends the sequence, and the same line is then tried against the first pattern, so a failed sequence
/// never hides the line that starts the next one.
/// </para>
/// </remarks>
public sealed class ProblemMatchSession
{
	private readonly ProblemMatcher _matcher;
	private readonly IReadOnlyList<ResolvedProblemPattern> _patterns;
	private readonly string? _baseDirectory;
	private readonly string?[] _fields = new string?[ResolvedProblemPattern.FieldCount];

	private int _next;

	internal ProblemMatchSession(ProblemMatcher matcher, IReadOnlyList<ResolvedProblemPattern> patterns, string? baseDirectory)
	{
		_matcher = matcher;
		_patterns = patterns;
		_baseDirectory = baseDirectory;
	}

	/// <summary>Reads the next line of the output.</summary>
	/// <param name="line">The line without its line terminator.</param>
	/// <returns>The problem that this line completes, or <see langword="null"/> when it completes none.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="line"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A line completes at most one problem. The last pattern of a sequence completes one, and a pattern that loops
	/// completes one for each line it matches, with the fields of the earlier patterns of the sequence.
	/// </remarks>
	public ProblemMatch? HandleLine(string line)
	{
		ArgumentNullException.ThrowIfNull(line);

		int last = _patterns.Count - 1;

		if (_next > 0)
		{
			ResolvedProblemPattern expected = _patterns[_next];

			if (FindMatch(expected.Regex, line) is { } match)
			{
				if (_next < last)
				{
					Capture(match, expected, _fields);
					_next++;

					return null;
				}

				ProblemMatch? problem = Build(match, expected);

				if (!expected.IsLoop)
					Reset();

				return problem;
			}

			Reset();
		}

		ResolvedProblemPattern first = _patterns[0];

		if (FindMatch(first.Regex, line) is not { } start)
			return null;

		if (last == 0)
			return Build(start, first);

		Capture(start, first, _fields);
		_next = 1;

		return null;
	}

	private ProblemMatch? Build(Match match, ResolvedProblemPattern pattern)
	{
		string?[] fields = [.. _fields];
		Capture(match, pattern, fields);

		if (fields[ResolvedProblemPattern.MessageField] is not { } message)
			return null;

		ProblemSeverity severity = ParseSeverity(fields[ResolvedProblemPattern.SeverityField]) ?? _matcher.DefaultSeverity;

		string? filePath = fields[ResolvedProblemPattern.FileField] is { } file
			? ProblemFileLocator.Find(file, _matcher.FileLocation, _baseDirectory)
			: null;

		return new ProblemMatch(severity, message)
		{
			FilePath = filePath,
			LineNumber = ParseNumber(fields[ResolvedProblemPattern.LineField]),
			ColumnNumber = ParseNumber(fields[ResolvedProblemPattern.ColumnField]),
			EndLineNumber = ParseNumber(fields[ResolvedProblemPattern.EndLineField]),
			EndColumnNumber = ParseNumber(fields[ResolvedProblemPattern.EndColumnField]),
			Code = fields[ResolvedProblemPattern.CodeField],
		};
	}

	private void Reset()
	{
		_next = 0;
		Array.Clear(_fields);
	}

	private static void Capture(Match match, ResolvedProblemPattern pattern, string?[] fields)
	{
		for (int field = 0; field < ResolvedProblemPattern.FieldCount; field++)
		{
			int number = pattern.GroupOf(field);

			if (number < 0)
				continue;

			Group group = match.Groups[number];

			if (group.Success && group.Value.Trim() is { Length: > 0 } value)
				fields[field] = value;
		}
	}

	private static Match? FindMatch(Regex regex, string line)
	{
		try
		{
			Match match = regex.Match(line);
			return match.Success ? match : null;
		}
		catch (RegexMatchTimeoutException)
		{
			// A line that the expression cannot decide within its match timeout is no match,
			// and the run goes on with the next line.
			return null;
		}
	}

	private static int? ParseNumber(string? text) =>
		int.TryParse(s: text, style: NumberStyles.None, provider: CultureInfo.InvariantCulture, result: out int number) && number > 0 ? number : null;

	private static ProblemSeverity? ParseSeverity(string? text)
	{
		return text?.ToLowerInvariant() switch
		{
			"error" or "err" or "fatal" or "fatal error" or "e" => ProblemSeverity.Error,
			"warning" or "warn" or "w" => ProblemSeverity.Warning,
			"info" or "information" or "note" or "hint" or "message" or "i" => ProblemSeverity.Information,
			_ => null,
		};
	}
}
