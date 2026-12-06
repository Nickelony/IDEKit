using Nickelony.CodeKit.Text.Diagnostics;

namespace Nickelony.CodeKit.Editor.Problems;

/// <summary>Chooses which problems a <see cref="ProblemTracker"/> shows.</summary>
/// <remarks>
/// A problem passes when its severity is one of <see cref="Severities"/> and <see cref="Text"/> occurs, ignoring case,
/// in its message, code, source, project or document. Equality compares <see cref="Severities"/> by reference, so
/// <see cref="ProblemTracker.SetFilter"/> with an equal but new set raises <see cref="ProblemTracker.Changed"/>.
/// </remarks>
public sealed record ProblemFilter
{
	/// <summary>The filter that shows every problem.</summary>
	public static ProblemFilter None { get; } = new();

	/// <summary>The severities to show, or <see langword="null"/> to show every severity.</summary>
	public IReadOnlySet<DiagnosticSeverity>? Severities { get; init; }

	/// <summary>The text a problem must hold, or <see langword="null"/> or blank for no text condition.</summary>
	public string? Text { get; init; }
}
