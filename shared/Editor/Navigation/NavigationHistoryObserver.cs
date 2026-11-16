using Nickelony.CodeKit.Editor.Navigation;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.Editor.Avalonia.Editing;
using Nickelony.CodeKit.Editor.Avalonia.Text;

namespace Nickelony.CodeKit.Editor.Avalonia.Navigation;

#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.CodeKit.Editor.Wpf.Editing;
using Nickelony.CodeKit.Editor.Wpf.Text;

namespace Nickelony.CodeKit.Editor.Wpf.Navigation;

#endif // AVALONIA

/// <summary>
/// Reports the caret moves, the edits and the focus of one <see cref="TextEditor"/>
/// to a <see cref="NavigationHistory"/>.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// A move of the caret is reported as a place the user went to only while the text area holds the keyboard focus.
/// The caret of a background editor moves when an edit shifts it, and that is no navigation.
/// </description>
/// </item>
/// <item>
/// <description>The editor taking the focus is reported, and so is <see cref="HandleActivated"/>.</description>
/// </item>
/// <item>
/// <description>
/// A change of the document is reported to <see cref="NavigationHistory.HandleTextChanged"/> and recorded as an edit
/// place when the text area holds the focus.
/// </description>
/// </item>
/// <item><description>A new document in the editor ends the observation of the old one.</description></item>
/// <item>
/// <description>
/// A document that several editors show is reported by one of them. The others set
/// <see cref="ReportsTextChanges"/> to <see langword="false"/>, because a change that every editor reported would move
/// the places once for each.
/// </description>
/// </item>
/// <item><description>The observer belongs to the thread of the editor.</description></item>
/// <item>
/// <description>
/// The observer also attaches the history to the editor, so each go-to
/// of the language-feature controllers and each pointer navigation records its jump without a call from the host.
/// Disposing the observer detaches it. See <see cref="CodeEditorNavigationExtensions.AttachNavigationHistory"/>.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class NavigationHistoryObserver : IDisposable
{
	private readonly TextEditor _editor;
	private readonly NavigationHistory _history;
	private readonly Func<bool> _hasFocus;
	private readonly IDisposable _attachment;

	private DocumentUri _documentUri;
	private TextDocument? _document;
	private bool _isDisposed;

	/// <param name="editor">The editor to observe.</param>
	/// <param name="documentUri">
	/// The URI of the document the editor shows, which <see cref="DocumentUri"/> follows a rename with.
	/// </param>
	/// <param name="history">The history that receives the reports.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public NavigationHistoryObserver(TextEditor editor, DocumentUri documentUri, NavigationHistory history)
		: this(
			editor: editor ?? throw new ArgumentNullException(nameof(editor)),
			documentUri,
			history,
			hasFocus: () => editor.TextArea.IsKeyboardFocusWithin
		) { }

	internal NavigationHistoryObserver(TextEditor editor, DocumentUri documentUri, NavigationHistory history, Func<bool> hasFocus)
	{
		_editor = editor;
		_documentUri = documentUri ?? throw new ArgumentNullException(nameof(documentUri));
		_history = history ?? throw new ArgumentNullException(nameof(history));
		_hasFocus = hasFocus;
		_attachment = editor.GetCodeEditor().AttachNavigationHistory(history);

		Attach(editor.Document);

		editor.DocumentChanged += HandleEditorDocumentChanged;
		editor.TextArea.Caret.PositionChanged += HandleCaretPositionChanged;
#if AVALONIA
		editor.TextArea.GotFocus += HandleGotFocus;
#else
		editor.TextArea.GotKeyboardFocus += HandleGotFocus;
#endif
	}

	/// <summary>The document the editor shows, which the host sets again after a rename.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public DocumentUri DocumentUri
	{
		get => _documentUri;
		set => _documentUri = value ?? throw new ArgumentNullException(nameof(DocumentUri));
	}

	/// <summary>
	/// Whether the observer reports the changes of the document, and records the edit places,
	/// which defaults to <see langword="true"/>.
	/// </summary>
	/// <remarks>
	/// The caret and the focus are reported whatever the value.
	/// </remarks>
	public bool ReportsTextChanges { get; set; } = true;

	/// <summary>Reads the caret and the selection of the editor as a location of its document.</summary>
	/// <returns>The location that a host passes to a step of the history as the place the user is at.</returns>
	public NavigationLocation CreateLocation()
	{
		TextArea textArea = _editor.TextArea;
		int caretOffset = textArea.Caret.Offset;

		TextRange selection =
			textArea.Selection.IsEmpty || textArea.Selection.SurroundingSegment is not { } segment
				? new TextRange(caretOffset, 0)
				: TextRange.FromBounds(segment.Offset, segment.EndOffset);

		return new NavigationLocation(DocumentUri: _documentUri, caretOffset, selection, PreferredDocumentLine: null);
	}

	/// <summary>
	/// Reports the caret of the editor as a place the user went to, whether or not the editor holds the keyboard focus.
	/// </summary>
	/// <remarks>
	/// A host calls it when the editor becomes the one the user works in without taking the focus,
	/// such as a click on its tab. While a step of the history is pending, the place becomes the starting point
	/// and nothing is recorded.
	/// </remarks>
	public void HandleActivated() => ReportPlace();

	/// <summary>
	/// Stops reporting and detaches from the editor and its document; a call on a disposed observer does nothing.
	/// </summary>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;

		_attachment.Dispose();

		_editor.DocumentChanged -= HandleEditorDocumentChanged;
		_editor.TextArea.Caret.PositionChanged -= HandleCaretPositionChanged;
#if AVALONIA
		_editor.TextArea.GotFocus -= HandleGotFocus;
#else
		_editor.TextArea.GotKeyboardFocus -= HandleGotFocus;
#endif

		Detach();
	}

	private void HandleEditorDocumentChanged(object? sender, EventArgs e)
	{
		Detach();
		Attach(_editor.Document);
	}

	private void HandleCaretPositionChanged(object? sender, EventArgs e)
	{
		if (_hasFocus())
			ReportPlace();
	}

	private void HandleGotFocus(object? sender, EventArgs e) => ReportPlace();

	private void HandleDocumentChanged(object? sender, DocumentChangeEventArgs e)
	{
		if (!ReportsTextChanges || _document is not { } document)
			return;

		IReadOnlyList<TextChange> changes = DocumentChangeConversion.ToTextChanges(e);

		if (changes.Count == 0)
			return;

		// A change that holds several replacements raises one event, and the conversion lists the replacements in order, each addressing the
		// text as the ones before it left it.
		foreach (TextChange change in changes)
			_history.HandleTextChanged(_documentUri, change);

		if (!_hasFocus())
			return;

		TextChange last = changes[^1];
		int caretOffset = last.Offset + last.InsertedLength;

		var location = new NavigationLocation(
			DocumentUri: _documentUri,
			caretOffset,
			Selection: new TextRange(caretOffset, 0),
			PreferredDocumentLine: null
		);

		_history.RecordEdit(location, new TextDocumentSnapshot(document));
	}

	private void ReportPlace()
	{
		if (_document is { } document)
			_history.Observe(CreateLocation(), new TextDocumentSnapshot(document));
	}

	private void Attach(TextDocument? document)
	{
		_document = document;

		if (document is not null)
			document.Changed += HandleDocumentChanged;
	}

	private void Detach()
	{
		if (_document is not null)
			_document.Changed -= HandleDocumentChanged;

		_document = null;
	}
}
