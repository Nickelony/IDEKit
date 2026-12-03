using Nickelony.CodeKit.Editor;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions;

/// <summary>Reports the caret, selection, and document of an editor to a <see cref="CodeActionController"/>.</summary>
/// <remarks>
/// The source listens to the caret, the selection, the document of the editor, and the content
/// of the document it currently shows. A document replacement raises <see cref="DocumentReplaced"/> after the editor
/// shows the new document, so the controller that reacts finds the new document in place. The events are raised
/// on the editor's thread.
/// </remarks>
internal sealed class CodeActionEditorContextSource : ICodeActionEditorContextSource
{
	private readonly CodeEditor _editor;

	/// <param name="editor">The editor whose context the source reports.</param>
	internal CodeActionEditorContextSource(CodeEditor editor)
	{
		_editor = editor;

		editor.CaretMoved += HandleContextChanged;
		editor.SelectionChanged += HandleContextChanged;
		editor.TextEdited += HandleTextEdited;
		editor.DocumentReplaced += HandleDocumentReplaced;
	}

	public event EventHandler? Changed;

	public event EventHandler? DocumentReplaced;

	public int? CaretLineNumber => _editor.HasDocument ? _editor.GetLineNumber(Math.Clamp(_editor.CaretOffset, 0, _editor.TextLength)) : null;

	public CodeActionEditorContext? Capture()
	{
		if (!_editor.HasDocument)
			return null;

		// The context carries a snapshot of the document: creating it is amortized constant time and copies
		// no text, so only a request builder that reads the text pays for the copy.
		ITextSnapshot snapshot = _editor.CaptureSnapshot();
		int caretOffset = Math.Clamp(_editor.CaretOffset, 0, _editor.TextLength);

		return new CodeActionEditorContext(snapshot, caretOffset, _editor.Selection.Length == 0 ? new TextRange(caretOffset, 0) : _editor.Selection);
	}

	public void Dispose()
	{
		_editor.CaretMoved -= HandleContextChanged;
		_editor.SelectionChanged -= HandleContextChanged;
		_editor.TextEdited -= HandleTextEdited;
		_editor.DocumentReplaced -= HandleDocumentReplaced;
	}

	private void HandleContextChanged(object? sender, EventArgs e) => Changed?.Invoke(this, EventArgs.Empty);

	private void HandleTextEdited(object? sender, TextEditedEventArgs e) => Changed?.Invoke(this, EventArgs.Empty);

	private void HandleDocumentReplaced(object? sender, EventArgs e) => DocumentReplaced?.Invoke(this, EventArgs.Empty);
}
