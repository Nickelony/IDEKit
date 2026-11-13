using Nickelony.CodeKit.Text.Diagnostics;

namespace Nickelony.CodeKit.Editor.Problems;

/// <summary>Counts problems by severity.</summary>
/// <param name="Errors">The problems of severity <see cref="DiagnosticSeverity.Error"/>.</param>
/// <param name="Warnings">The problems of severity <see cref="DiagnosticSeverity.Warning"/>.</param>
/// <param name="Information">The problems of severity <see cref="DiagnosticSeverity.Information"/>.</param>
/// <param name="Hints">The problems of severity <see cref="DiagnosticSeverity.Hint"/> and of no severity.</param>
public readonly record struct ProblemCounts(int Errors, int Warnings, int Information, int Hints)
{
	/// <summary>Every problem counted.</summary>
	public int Total => Errors + Warnings + Information + Hints;
}
