using Nickelony.CodeKit.Editor.Context;
using Nickelony.CodeKit.Editor.Notifications;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIAEDIT
using AvaloniaEdit;
using AvaloniaEdit.Rendering;
#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Rendering;
#endif

#if AVALONIAEDIT

namespace Nickelony.CodeKit.Editor.Avalonia.Context;

#else

namespace Nickelony.CodeKit.Editor.Wpf.Context;

#endif

/// <summary>
/// Gives <see cref="EditorContextService"/> the text, the caret, the selection and the visible lines of a <see cref="TextEditor"/>.
/// </summary>
/// <remarks>
/// <see cref="IChangeNotificationSource.Changed"/> is raised for a change of the text, the caret, the selection or the scroll position.
/// The document follows the editor for its lifetime and belongs to the thread of the editor, so <see cref="Dispose"/> detaches it.
/// </remarks>
public sealed class TextEditorContextDocument : IEditorContextDocument, IDisposable
{
	private readonly TextEditor _editor;
	private readonly Func<bool> _isActive;
	private readonly Func<bool>? _isDirty;

	private TextView? _textView;

	/// <param name="editor">The editor whose view the document captures.</param>
	/// <param name="documentUri">The URI the host opened the document with.</param>
	/// <param name="isActive">Tells whether the person works in this document now.</param>
	/// <param name="languageId">The language of the document, or <see langword="null"/> when the host names none.</param>
	/// <param name="isDirty">Tells whether the document has unsaved changes, or <see langword="null"/> when the host does not track it.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="editor"/>, <paramref name="documentUri"/> or <paramref name="isActive"/> is <see langword="null"/>.
	/// </exception>
	public TextEditorContextDocument(TextEditor editor, DocumentUri documentUri, Func<bool> isActive, string? languageId = null, Func<bool>? isDirty = null)
	{
		ArgumentNullException.ThrowIfNull(editor);
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(isActive);

		_editor = editor;
		_isActive = isActive;
		_isDirty = isDirty;

		DocumentUri = documentUri;
		LanguageId = languageId;

		_editor.TextChanged += HandleEditorChanged;
		_editor.TextArea.Caret.PositionChanged += HandleEditorChanged;
		_editor.TextArea.SelectionChanged += HandleEditorChanged;

		_textView = _editor.TextArea.TextView;
		_textView.ScrollOffsetChanged += HandleEditorChanged;
	}

	/// <inheritdoc/>
	public event EventHandler? Changed;

	/// <inheritdoc/>
	public DocumentUri DocumentUri { get; }

	/// <inheritdoc/>
	public string? LanguageId { get; }

	/// <inheritdoc/>
	public bool IsActive => _isActive();

	/// <inheritdoc/>
	public bool IsDirty => _isDirty?.Invoke() ?? false;

	/// <inheritdoc/>
	public EditorViewSnapshot CaptureView()
	{
		string text = _editor.Document?.Text ?? string.Empty;
		int length = text.Length;

		int caret = Math.Clamp(_editor.CaretOffset, 0, length);
		int selectionLength = Math.Clamp(_editor.SelectionLength, 0, length);
		int selectionStart = Math.Clamp(_editor.SelectionStart, 0, length - selectionLength);

		(int? first, int? last) = ReadVisibleLines();

		return new EditorViewSnapshot(text, CaretOffset: caret, Selection: new TextRange(selectionStart, selectionLength), FirstVisibleLine: first, LastVisibleLine: last);
	}

	/// <summary>Stops following the editor.</summary>
	public void Dispose()
	{
		if (_textView is not { } textView)
			return;

		_textView = null;

		_editor.TextChanged -= HandleEditorChanged;
		_editor.TextArea.Caret.PositionChanged -= HandleEditorChanged;
		_editor.TextArea.SelectionChanged -= HandleEditorChanged;
		textView.ScrollOffsetChanged -= HandleEditorChanged;
	}

	// The lines the editor drew last: an editor that was never laid out, or whose lines an edit invalidated, has none yet.
	private (int? First, int? Last) ReadVisibleLines()
	{
		TextView textView = _editor.TextArea.TextView;

		if (!textView.VisualLinesValid || textView.Document is null || textView.VisualLines.Count == 0)
			return (null, null);

		return (textView.VisualLines[0].FirstDocumentLine.LineNumber - 1, textView.VisualLines[^1].LastDocumentLine.LineNumber - 1);
	}

	private void HandleEditorChanged(object? sender, EventArgs e) => Changed?.Invoke(this, EventArgs.Empty);
}
