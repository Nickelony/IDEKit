using Nickelony.CodeKit.Text.Editing;
#if AVALONIAEDIT
using AvaloniaEdit;
using AvaloniaEdit.Document;
#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
#endif

#if AVALONIAEDIT

namespace Nickelony.CodeKit.Editor.Avalonia.Editing;

#else

namespace Nickelony.CodeKit.Editor.Wpf.Editing;

#endif

/// <summary>
/// Records the changes of an editor's document in a <see cref="ChangeTracker"/>, so a late answer can be carried through the typing
/// since its request.
/// </summary>
/// <remarks>
/// <para>
/// A host creates one tracker for an editor, passes it to the features that map late answers, and disposes it with the editor.
/// Each change of the document is recorded with its offset change map when it has one, so a batch applied as one replacement still moves
/// an edit that lies between its operations. A new document in the editor resets the tracker, because the offsets of the old document mean
/// nothing in the new one.
/// </para>
/// <para>
/// The tracker grows with every change until <see cref="ChangeTracker.Discard"/> forgets the old ones, so a host that keeps a tracker for long
/// discards the changes before its oldest open request.
/// </para>
/// </remarks>
public sealed class TextEditorChangeTracker : IDisposable
{
	private readonly TextEditor _editor;

	private TextDocument? _document;
	private bool _isDisposed;

	/// <param name="editor">The editor whose document is recorded.</param>
	/// <exception cref="ArgumentNullException"><paramref name="editor"/> is <see langword="null"/>.</exception>
	public TextEditorChangeTracker(TextEditor editor)
	{
		ArgumentNullException.ThrowIfNull(editor);

		_editor = editor;

		Attach(editor.Document);

		editor.DocumentChanged += HandleEditorDocumentChanged;
	}

	/// <summary>The tracker of the changes, which a feature maps its edits through.</summary>
	public ChangeTracker Tracker { get; } = new();

	/// <summary>Stops recording and detaches from the editor and its document; a call on a disposed tracker does nothing.</summary>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;

		_editor.DocumentChanged -= HandleEditorDocumentChanged;

		Detach();
	}

	private void HandleEditorDocumentChanged(object? sender, EventArgs e)
	{
		Detach();
		Tracker.Reset();
		Attach(_editor.Document);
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

	private void HandleDocumentChanged(object? sender, DocumentChangeEventArgs e)
	{
		// An update that holds several replacements raises one event for the whole span, and its map holds the replacements in order, each
		// addressing the text as the ones before it left it.
		if (e.OffsetChangeMap is { Count: > 0 } map)
		{
			foreach (OffsetChangeMapEntry entry in map)
				Tracker.Record(entry.Offset, entry.RemovalLength, entry.InsertionLength);

			return;
		}

		Tracker.Record(e.Offset, e.RemovalLength, e.InsertionLength);
	}
}
