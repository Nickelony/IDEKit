using Nickelony.CodeKit.Editor;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions;

/// <summary>
/// Reports one pinned diagnostic of an editor as the editor context that a <see cref="CodeActionController"/> builds
/// its requests from.
/// </summary>
/// <remarks>
/// The selected range is the range of the diagnostic, wherever the caret is, and the source
/// reports none while no diagnostic is pinned. An edit of the document unpins the diagnostic, because its range
/// addresses the text that was edited, and a document replacement unpins it and raises <see cref="DocumentReplaced"/>
/// after the editor shows the new document. The events are raised on the editor's thread.
/// </remarks>
internal sealed class DiagnosticEditorContextSource : ICodeActionEditorContextSource
{
	private readonly CodeEditor _editor;

	/// <param name="editor">The editor whose document the diagnostic belongs to.</param>
	internal DiagnosticEditorContextSource(CodeEditor editor)
	{
		_editor = editor;

		editor.TextEdited += HandleTextEdited;
		editor.DocumentReplaced += HandleDocumentReplaced;
	}

	public event EventHandler? Changed;

	public event EventHandler? DocumentReplaced;

	/// <summary>The pinned diagnostic, or <see langword="null"/> while none is pinned.</summary>
	internal Diagnostic? Diagnostic { get; private set; }

	public int? CaretLineNumber =>
		Diagnostic is { } diagnostic && _editor.HasDocument
			? _editor.GetLineNumber(Math.Clamp(diagnostic.Range.Offset, 0, _editor.TextLength))
			: null;

	/// <summary>
	/// Pins a diagnostic, which replaces the one that was pinned and raises <see cref="Changed"/> unless the two
	/// are equal.
	/// </summary>
	/// <param name="diagnostic">The diagnostic to report as the selection.</param>
	internal void Pin(Diagnostic diagnostic)
	{
		bool changed = !diagnostic.Equals(Diagnostic);

		Diagnostic = diagnostic;

		if (changed)
			Changed?.Invoke(this, EventArgs.Empty);
	}

	public CodeActionEditorContext? Capture()
	{
		// A diagnostic that reaches past the text addresses text the editor does not show, so the source reports no selection for it.
		if (Diagnostic is not { } diagnostic || !_editor.HasDocument || diagnostic.Range.EndOffset > _editor.TextLength)
			return null;

		return new CodeActionEditorContext(_editor.CaptureSnapshot(), diagnostic.Range.Offset, diagnostic.Range);
	}

	public void Dispose()
	{
		_editor.TextEdited -= HandleTextEdited;
		_editor.DocumentReplaced -= HandleDocumentReplaced;
	}

	private void HandleTextEdited(object? sender, TextEditedEventArgs e)
	{
		Diagnostic = null;
		Changed?.Invoke(this, EventArgs.Empty);
	}

	private void HandleDocumentReplaced(object? sender, EventArgs e)
	{
		Diagnostic = null;
		DocumentReplaced?.Invoke(this, EventArgs.Empty);
	}
}
