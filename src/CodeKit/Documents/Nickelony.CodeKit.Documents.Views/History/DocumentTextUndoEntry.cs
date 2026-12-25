using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.Undo;

namespace Nickelony.CodeKit.Documents.Views.History;

/// <summary>
/// The entry of a text change of a document: an undo puts the text before back through the store and a redo puts
/// the text after back.
/// </summary>
/// <remarks>
/// <para>
/// The entry belongs to a document and not to a name: each check and each run asks the history for the name that the
/// document has now, so a rename or a save-as takes the entry along and never leaves it with the old file.
/// </para>
/// <para>
/// The check reads the text of the document after its views published what they hold back, or takes the text that an
/// earlier entry of the same run will leave, and it answers blocked when that is not what the change left, because
/// replacing it would overwrite a later change.
/// </para>
/// <para>
/// A document that the store does not track and that has a file goes through the file,
/// as the entry of a workspace edit does: the entry opens the file, checks its text, writes and saves the change,
/// and closes the document again. A document with no file answers obsolete.
/// </para>
/// </remarks>
internal sealed class DocumentTextUndoEntry(
	DocumentHistoryTracker histories,
	UndoHistory history,
	string description,
	string beforeText,
	string afterText,
	string? author
) : IUndoEntry, IForeseeableFileChange
{
	/// <inheritdoc/>
	public string Description { get; } = description;

	/// <inheritdoc/>
	public string? Author { get; } = author;

	/// <inheritdoc/>
	public bool ChecksContent => true;

	/// <inheritdoc/>
	public ValueTask<UndoReadiness> CheckUndoAsync(CancellationToken cancellationToken) => CheckAsync(redo: false, cancellationToken);

	/// <inheritdoc/>
	public ValueTask<UndoReadiness> CheckRedoAsync(CancellationToken cancellationToken) => CheckAsync(redo: true, cancellationToken);

	/// <inheritdoc/>
	public ValueTask UndoAsync(CancellationToken cancellationToken)
	{
		DocumentUri documentUri = histories.LocateDocument(history);

		return FindFileEntry(documentUri) is { } file
			? file.UndoAsync(cancellationToken)
			: histories.ReplaceTextAsync(documentUri, expected: afterText, beforeText, cancellationToken);
	}

	/// <inheritdoc/>
	public ValueTask RedoAsync(CancellationToken cancellationToken)
	{
		DocumentUri documentUri = histories.LocateDocument(history);

		return FindFileEntry(documentUri) is { } file
			? file.RedoAsync(cancellationToken)
			: histories.ReplaceTextAsync(documentUri, expected: beforeText, afterText, cancellationToken);
	}

	/// <inheritdoc/>
	public FileForecast Foresee(FileForecast files, bool isRedo) => histories.ForeseeText(files, history, isRedo ? afterText : beforeText);

	/// <summary>
	/// Creates the entry that changes the file of the document, or answers <see langword="null"/> while the store tracks
	/// the document or it has no file.
	/// </summary>
	private IUndoEntry? FindFileEntry(DocumentUri documentUri)
	{
		return documentUri.LocalPath is { } path && !histories.IsTracked(documentUri)
			? histories.CreateFileTextEntry(filePath: path, Description, beforeText, afterText)
			: null;
	}

	private async ValueTask<UndoReadiness> CheckAsync(bool redo, CancellationToken cancellationToken)
	{
		string expected = redo ? beforeText : afterText;
		DocumentUri documentUri = histories.LocateDocument(history);

		// Another entry of the step can change the document first, so what it holds now is no matter of this one.
		switch (histories.Follow(histories.ForeseeFiles(redo), history))
		{
			case null:
				return UndoReadiness.Blocked($"'{documentUri}' was deleted after \"{Description}\".");

			case { Text: { } text }:
				return text == expected ? UndoReadiness.Ready : Changed(documentUri);

			// Nobody knows the text before the other entry brought the document, so the run compares it.
			case { DiskPath: null }:
				return UndoReadiness.Ready;
		}

		if (FindFileEntry(documentUri) is { } file)
		{
			// A file that is gone cannot return.
			if (!File.Exists(documentUri.LocalPath))
				return UndoReadiness.Obsolete($"'{documentUri}' is not open in the store and has no file.");

			return redo
				? await file.CheckRedoAsync(cancellationToken).ConfigureAwait(false)
				: await file.CheckUndoAsync(cancellationToken).ConfigureAwait(false);
		}

		string? current = await histories.PublishAndReadTextAsync(documentUri, cancellationToken).ConfigureAwait(false);

		if (current is null)
		{
			return histories.IsTracked(documentUri)
				? UndoReadiness.Blocked($"A view of '{documentUri}' holds an edit that it cannot publish.")
				: UndoReadiness.Obsolete($"'{documentUri}' is not open in the store.");
		}

		return current == expected ? UndoReadiness.Ready : Changed(documentUri);
	}

	private UndoReadiness Changed(DocumentUri documentUri) => UndoReadiness.Blocked($"'{documentUri}' changed after \"{Description}\".");
}
