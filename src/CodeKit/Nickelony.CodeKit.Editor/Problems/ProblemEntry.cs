using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Problems;

/// <summary>Describes one problem in a document, such as a diagnostic of a language server or an error of a build.</summary>
/// <param name="DocumentUri">The document the problem is in.</param>
/// <param name="Severity">How serious the problem is.</param>
/// <param name="Message">What is wrong.</param>
/// <param name="Range">The zero-based lines and characters the problem covers.</param>
public sealed record ProblemEntry(DocumentUri DocumentUri, DiagnosticSeverity Severity, string Message, TextPositionRange Range)
{
	/// <summary>The tool that reported the problem, such as a language server or a compiler; <see langword="null"/> when it is not known.</summary>
	public string? Source { get; init; }

	/// <summary>The code the tool gave the problem, such as <c>CS0103</c>; <see langword="null"/> when it gave none.</summary>
	public string? Code { get; init; }

	/// <summary>The project the document belongs to; <see langword="null"/> when it belongs to none.</summary>
	public string? Project { get; init; }
}
