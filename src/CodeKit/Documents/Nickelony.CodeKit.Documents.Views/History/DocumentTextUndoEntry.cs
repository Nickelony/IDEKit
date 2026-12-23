using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.Undo;

namespace Nickelony.CodeKit.Documents.Views.History;

/// <summary>
/// The entry of a text change of a document: an undo puts the text before back through the store and a redo puts
/// the text after back.
/// </summary>
/// <remarks>
/// <para>
/// The check reads the text of the document after its views published what they hold back, and it answers blocked
/// when the text is not what the change left, because replacing it would overwrite a later change.
/// </para>
/// <para>
/// A document that the store does not track and that has a file goes through the file,
/// as the entry of a workspace edit does: the entry opens the file, checks its text, writes and saves the change,
/// and closes the document again. A document with no file answers obsolete.
/// </para>
/// </remarks>
internal sealed class DocumentTextUndoEntry(
	DocumentHistoryTracker histories,
	DocumentUri documentUri,
	string description,
	string beforeText,
	string afterText,
	string? author
) : IUndoEntry
{
	private IUndoEntry? _fileEntry;

	/// <inheritdoc/>
	public string Description { get; } = description;

	/// <inheritdoc/>
	public string? Author { get; } = author;

	/// <inheritdoc/>
	public async ValueTask<UndoReadiness> CheckUndoAsync(CancellationToken cancellationToken)
	{
		return await CheckFileAsync(redo: false, cancellationToken).ConfigureAwait(false)
			?? await CheckAsync(expected: afterText, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask<UndoReadiness> CheckRedoAsync(CancellationToken cancellationToken)
	{
		return await CheckFileAsync(redo: true, cancellationToken).ConfigureAwait(false)
			?? await CheckAsync(expected: beforeText, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public ValueTask UndoAsync(CancellationToken cancellationToken) =>
		FindFileEntry() is { } file ? file.UndoAsync(cancellationToken) : histories.ReplaceTextAsync(documentUri, beforeText, cancellationToken);

	/// <inheritdoc/>
	public ValueTask RedoAsync(CancellationToken cancellationToken) =>
		FindFileEntry() is { } file ? file.RedoAsync(cancellationToken) : histories.ReplaceTextAsync(documentUri, afterText, cancellationToken);

	/// <summary>
	/// Finds the entry that changes the file of the document, or <see langword="null"/> while the store tracks
	/// the document or it has no file.
	/// </summary>
	private IUndoEntry? FindFileEntry()
	{
		return documentUri.LocalPath is { } path && !histories.IsTracked(documentUri)
			? _fileEntry ??= histories.CreateFileTextEntry(filePath: path, Description, beforeText, afterText)
			: null;
	}

	// Checks the file of an untracked document, or answers null for a document that the store tracks. A file that is gone cannot return.
	private async ValueTask<UndoReadiness?> CheckFileAsync(bool redo, CancellationToken cancellationToken)
	{
		if (FindFileEntry() is not { } file)
			return null;

		if (!File.Exists(documentUri.LocalPath))
			return UndoReadiness.Obsolete($"'{documentUri}' is not open in the store and has no file.");

		return redo
			? await file.CheckRedoAsync(cancellationToken).ConfigureAwait(false)
			: await file.CheckUndoAsync(cancellationToken).ConfigureAwait(false);
	}

	private async ValueTask<UndoReadiness> CheckAsync(string expected, CancellationToken cancellationToken)
	{
		string? current = await histories.PublishAndReadTextAsync(documentUri, cancellationToken).ConfigureAwait(false);

		if (current is null)
		{
			return histories.IsTracked(documentUri)
				? UndoReadiness.Blocked($"A view of '{documentUri}' holds an edit that it cannot publish.")
				: UndoReadiness.Obsolete($"'{documentUri}' is not open in the store.");
		}

		return string.Equals(current, expected, StringComparison.Ordinal)
			? UndoReadiness.Ready
			: UndoReadiness.Blocked($"'{documentUri}' changed after \"{Description}\".");
	}
}
