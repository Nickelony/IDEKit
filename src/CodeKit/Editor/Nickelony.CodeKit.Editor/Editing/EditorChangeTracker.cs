using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.Editor.Editing;

/// <summary>
/// Records the changes of an editor's document in a <see cref="Text.Editing.ChangeTracker"/>, so a late answer can be carried
/// through the typing since its request.
/// </summary>
/// <remarks>
/// <para>
/// A host creates one tracker for an editor, passes it to the features that map late answers,
/// and disposes it with the editor. Each change of the document is recorded with its offset change
/// map when it has one, so a batch applied as one replacement still moves an edit that lies between its operations.
/// A new document in the editor resets the tracker, because the offsets of the old document mean
/// nothing in the new one.
/// </para>
/// <para>
/// The tracker grows with every change until <see cref="ChangeTracker.DiscardBefore"/> forgets the old ones, so a host
/// that keeps a tracker for long discards the changes before its oldest open request.
/// </para>
/// </remarks>
public sealed class EditorChangeTracker : IDisposable
{
	private readonly CodeEditor _editor;

	private bool _isDisposed;

	/// <param name="editor">The editor whose document is recorded.</param>
	/// <exception cref="ArgumentNullException"><paramref name="editor"/> is <see langword="null"/>.</exception>
	public EditorChangeTracker(CodeEditor editor)
	{
		ArgumentNullException.ThrowIfNull(editor);

		_editor = editor;

		editor.TextEdited += HandleTextEdited;
		editor.DocumentReplaced += HandleDocumentReplaced;
	}

	/// <summary>The tracker of the changes, which a feature maps its edits through.</summary>
	public ChangeTracker ChangeTracker { get; } = new();

	/// <summary>
	/// Stops recording and detaches from the editor and its document; a call on a disposed tracker does nothing.
	/// </summary>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;

		_editor.TextEdited -= HandleTextEdited;
		_editor.DocumentReplaced -= HandleDocumentReplaced;
	}

	private void HandleDocumentReplaced(object? sender, EventArgs e) => ChangeTracker.Reset();

	private void HandleTextEdited(object? sender, TextEditedEventArgs e)
	{
		// An update that holds several replacements raises one event for the whole span, and the changes hold the replacements in order,
		// each addressing the text as the ones before it left it.
		foreach (TextChange change in e.Changes)
			ChangeTracker.Record(change);
	}
}
