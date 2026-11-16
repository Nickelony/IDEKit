using Nickelony.CodeKit.Editor.Context;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Commands.Tests;

/// <summary>
/// An open document with a given text, caret, selection and diagnostics, for the context the editor commands read.
/// </summary>
internal sealed class FakeContextDocument(DocumentUri documentUri, string text) : IEditorContextDocument, IContextDiagnosticsSource
{
	public DocumentUri DocumentUri { get; } = documentUri;

	public string? LanguageId { get; init; }

	public bool IsActive { get; init; }

	public bool IsDirty { get; init; }

	public int CaretOffset { get; init; }

	public TextRange Selection { get; init; }

	/// <summary>The ranges the document reports as warnings.</summary>
	public TextRange[] Warnings { get; init; } = [];

	public event EventHandler? Changed
	{
		add { }
		remove { }
	}

	public EditorViewSnapshot CaptureView() => new(text, CaretOffset, Selection, FirstVisibleLine: 0, LastVisibleLine: 2);

	public IReadOnlyList<DiagnosticContext> GetDiagnostics(DocumentUri documentUri, TextLineMap lines)
	{
		return
		[
			.. Warnings.Select(range => new DiagnosticContext(
				Severity: DiagnosticSeverity.Warning,
				Message: "problem",
				Code: "W1",
				Source: null,
				Range: lines.GetPositionRange(range)
			)),
		];
	}
}
