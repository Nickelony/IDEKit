using Nickelony.CodeKit.Editor.Problems;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.Tasks;

namespace Nickelony.CodeKit.Editor.Tasks;

/// <summary>
/// Converts the problems that a task found, which count lines and columns from 1 as a tool prints them, to the entries
/// of a problems list.
/// </summary>
internal static class TaskProblemConversion
{
	internal static ProblemEntry ToEntry(string taskName, ProblemMatch problem)
	{
		return new ProblemEntry(
			DocumentUri: ToDocumentUri(taskName, problem.FilePath),
			Severity: ToSeverity(problem.Severity),
			Message: problem.Message,
			Range: ToRange(problem)
		)
		{
			Source = taskName,
			Code = problem.Code,
		};
	}

	// A problem with no file is about the run, so it lists under the name of its task.
	private static DocumentUri ToDocumentUri(string taskName, string? filePath)
	{
		if (filePath is null)
			return DocumentUri.Untitled(taskName);

		try
		{
			return DocumentUri.FromLocalPath(filePath);
		}
		catch (UriFormatException)
		{
			// A name that no file URI can spell lists under the task, as a problem with no file does.
			return DocumentUri.Untitled(taskName);
		}
	}

	private static DiagnosticSeverity ToSeverity(ProblemSeverity severity)
	{
		return severity switch
		{
			ProblemSeverity.Error => DiagnosticSeverity.Error,
			ProblemSeverity.Warning => DiagnosticSeverity.Warning,
			ProblemSeverity.Information => DiagnosticSeverity.Information,
			_ => throw new ArgumentOutOfRangeException(nameof(severity), severity, "The severity is not one that a matcher produces."),
		};
	}

	// A problem with no end is an empty range at its start, and an end that lies before the start is no end.
	private static TextPositionRange ToRange(ProblemMatch problem)
	{
		var start = new TextPosition(Line: ZeroBased(problem.LineNumber), Character: ZeroBased(problem.ColumnNumber));

		if (problem.EndLineNumber is null && problem.EndColumnNumber is null)
			return new TextPositionRange(start, start);

		int endLineIndex = problem.EndLineNumber is { } endLineNumber ? ZeroBased(endLineNumber) : start.Line;

		int endCharacter =
			problem.EndColumnNumber is { } endColumnNumber ? ZeroBased(endColumnNumber)
			: problem.EndLineNumber is null ? start.Character
			: 0;

		var end = new TextPosition(endLineIndex, endCharacter);

		return new TextPositionRange(start, end < start ? start : end);
	}

	private static int ZeroBased(int? oneBased) => oneBased is { } number ? Math.Max(0, number - 1) : 0;
}
