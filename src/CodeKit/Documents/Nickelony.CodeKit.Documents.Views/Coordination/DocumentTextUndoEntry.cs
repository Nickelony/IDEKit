using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.Undo;

namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>
/// The entry of a text change of a document: an undo puts the text before back through the store and a redo puts the text after back.
/// </summary>
/// <remarks>
/// The check reads the text of the document after its views published what they hold back, and it answers blocked when the text
/// is not what the change left, because replacing it would overwrite a later change, and obsolete when the store does not track the document.
/// </remarks>
internal sealed class DocumentTextUndoEntry(DocumentHistoryTracker histories, DocumentUri documentUri, string description, string textBefore, string textAfter) : IUndoEntry
{
	public string Description { get; } = description;

	public async ValueTask<UndoReadiness> CheckUndoAsync(CancellationToken cancellationToken) =>
		await CheckAsync(expected: textAfter, cancellationToken).ConfigureAwait(false);

	public async ValueTask<UndoReadiness> CheckRedoAsync(CancellationToken cancellationToken) =>
		await CheckAsync(expected: textBefore, cancellationToken).ConfigureAwait(false);

	public ValueTask UndoAsync(CancellationToken cancellationToken) => histories.ReplaceTextAsync(documentUri, textBefore, cancellationToken);

	public ValueTask RedoAsync(CancellationToken cancellationToken) => histories.ReplaceTextAsync(documentUri, textAfter, cancellationToken);

	private async ValueTask<UndoReadiness> CheckAsync(string expected, CancellationToken cancellationToken)
	{
		string? current = await histories.ReadTextAsync(documentUri, cancellationToken).ConfigureAwait(false);

		if (current is null)
		{
			return histories.IsTracked(documentUri)
				? UndoReadiness.Blocked($"A view of '{documentUri}' holds an edit that it cannot publish.")
				: UndoReadiness.Obsolete($"'{documentUri}' is not open in the store.");
		}

		return string.Equals(current, expected, StringComparison.Ordinal) ? UndoReadiness.Ready : UndoReadiness.Blocked($"'{documentUri}' changed after \"{Description}\".");
	}
}
