using Nickelony.CodeKit.LanguageFeatures.Controllers.Formatting;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.LanguageFeatures.Formatting;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIAEDIT
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia.Editing;
using Nickelony.CodeKit.Editor.Avalonia.Formatting;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf.Editing;
using Nickelony.CodeKit.Editor.Wpf.Formatting;
#endif

#if AVALONIAEDIT

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Formatting;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Formatting;

#endif

/// <summary>Formats an editor's document with the edits that an <see cref="IFormattingProvider"/> answers.</summary>
/// <param name="documentFormatterService">
/// The service that applies the validated batch, or <see langword="null"/> to use a <see cref="DocumentFormatterService"/>.
/// </param>
/// <remarks>
/// <see cref="FormattingPlanner"/> turns the provider's answer into one validated batch, so a batch with an edit outside the document
/// or two conflicting edits is applied in full or not at all. The apply half is the base binding's <see cref="IDocumentFormatterService"/>,
/// which applies the batch as one undo step and keeps the caret, the selection, and the scroll position. The editor's thread calls and resumes
/// the asynchronous method.
/// </remarks>
public sealed class FormattingService(IDocumentFormatterService? documentFormatterService = null)
{
	private readonly IDocumentFormatterService _documentFormatterService = documentFormatterService ?? new DocumentFormatterService();

	/// <summary>Asks the provider to format the editor's document and applies the answer.</summary>
	/// <param name="editor">The editor to update.</param>
	/// <param name="provider">The provider that answers the formatting request.</param>
	/// <param name="documentUri">The URI of the document that the provider's edits address.</param>
	/// <param name="options">The tab size and indentation choice of the request.</param>
	/// <param name="editTarget">
	/// The host-owned target to which the edits are applied, or <see langword="null"/> to edit the editor's document directly. A supplied target
	/// must hold the same content as the editor's document.
	/// </param>
	/// <param name="changeTracker">
	/// The tracker of the editor's changes, or <see langword="null"/> to report a document that changed while the provider worked as stale.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>How the formatting ended.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="editor"/>, <paramref name="provider"/>, or <paramref name="options"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The editor has no document assigned, or a supplied target's content does not match the editor's document.
	/// </exception>
	/// <remarks>
	/// The provider's edits for <paramref name="documentUri"/> are the only ones applied, and the document text is compared with the text
	/// of the request after the provider answers, so an edit the user made in the meantime reports <see cref="FormattingOutcome.Stale"/>
	/// instead of being overwritten. With a <paramref name="changeTracker"/>, the answer's edits move through the typing since the request,
	/// and only typing that overlaps the text an edit replaces reports <see cref="FormattingOutcome.Stale"/>. A token canceled before the edits
	/// are applied reports <see cref="FormattingOutcome.Canceled"/>.
	/// </remarks>
	public async Task<FormattingOutcome> FormatDocumentAsync(
		TextEditor editor,
		IFormattingProvider provider,
		DocumentUri documentUri,
		FormattingOptions options,
		ITextEditTarget? editTarget = null,
		TextEditorChangeTracker? changeTracker = null,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(editor);
		ArgumentNullException.ThrowIfNull(provider);

		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(options);

		if (editor.Document is null)
			throw new InvalidOperationException("The editor has no document assigned.");

		if (cancellationToken.IsCancellationRequested)
			return FormattingOutcome.Canceled;

		string requestedText = editor.Text;
		long requestedVersion = changeTracker?.Tracker.Version ?? 0;
		WorkspaceEdit? response;

		try
		{
			response = await provider
				.GetFormattingEditsAsync(new FormattingRequest(documentUri, requestedText, options), cancellationToken)
				.ConfigureAwait(true);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			return FormattingOutcome.Canceled;
		}

		if (cancellationToken.IsCancellationRequested)
			return FormattingOutcome.Canceled;

		if (editor.Document is null)
			return FormattingOutcome.Stale;

		bool isTextChanged = !string.Equals(editor.Text, requestedText, StringComparison.Ordinal);

		if (isTextChanged && changeTracker is null)
			return FormattingOutcome.Stale;

		if (!FormattingPlanner.TryPlan(documentText: requestedText, documentUri, response, out PreparedTextEdits edits, out FormattingOutcome failure))
			return failure;

		if (changeTracker is not null && isTextChanged)
		{
			PreparedTextEdits? carried = CarryThroughTyping(
				tracker: changeTracker.Tracker,
				requestedText,
				currentText: editor.Text,
				edits,
				requestedVersion
			);

			if (carried is null)
				return FormattingOutcome.Stale;

			edits = carried;
		}

		_documentFormatterService.ApplyEdits(editor, edits, editTarget);

		return FormattingOutcome.Applied;
	}

	// The tracker may not have seen every change, so each carried edit must still replace the text it replaced in the request.
	private static PreparedTextEdits? CarryThroughTyping(
		ChangeTracker tracker,
		string requestedText,
		string currentText,
		PreparedTextEdits edits,
		long requestedVersion
	)
	{
		if (!tracker.TryMap(edits, requestedVersion, out PreparedTextEdits? carried))
			return null;

		for (int index = 0; index < edits.Operations.Count; index++)
		{
			TextRange original = edits.Operations[index].Range;
			TextRange moved = carried.Operations[index].Range;

			bool isSameText =
				moved.EndOffset <= currentText.Length
				&& requestedText.AsSpan(original.Offset, original.Length).SequenceEqual(currentText.AsSpan(moved.Offset, moved.Length));

			if (!isSameText)
				return null;
		}

		return carried;
	}
}
