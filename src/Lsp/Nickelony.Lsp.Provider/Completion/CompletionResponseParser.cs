using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Markup;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Validation;

namespace Nickelony.Lsp.Provider;

internal static class CompletionResponseParser
{
	/// <summary>Parses a sequence of typed completion-item payloads into shared completion items.</summary>
	/// <remarks>
	/// The projection is protocol-faithful: every payload with a usable label becomes one item,
	/// in response order, and duplicate entries stay visible exactly as the server sent them - the protocol permits
	/// duplicates and established clients pass the server list through unchanged. Each item receives
	/// its own priority hint and, when it needs a resolve round trip, its own resolve callback.
	/// </remarks>
	internal static IReadOnlyList<CompletionItem> Parse(
		IEnumerable<Protocol.CompletionItemPayload> itemPayloads,
		TextLineMap lineMap,
		CompletionResolveFactory? resolveFactory = null,
		CompletionCommandReader? commands = null
	)
	{
		// Materialize the payloads so the protocol ordering key (sortText, falling back to the label)
		// can be ranked across the whole list before each item receives its priority hint.
		Protocol.CompletionItemPayload[] payloads = [.. itemPayloads];
		int[] priorityRanks = CompletionPriorityRanker.GetRanks(payloads);

		var items = new List<CompletionItem>(payloads.Length);

		for (int itemIndex = 0; itemIndex < payloads.Length; itemIndex++)
		{
			CompletionItem? item = ParseItem(
				itemPayload: payloads[itemIndex],
				priorityRank: priorityRanks[itemIndex],
				lineMap,
				command: commands?.Read(payloads[itemIndex], lineMap) ?? default
			);

			if (item is null)
				continue;

			// The callback is attached per item, so server-identical entries each carry their own
			// resolve round trip.
			if (resolveFactory is not null && ItemNeedsResolve(item, payloads[itemIndex]))
				item = item.WithResolveCallback(resolveFactory(item, payloads[itemIndex], priorityRanks[itemIndex]));

			items.Add(item);
		}

		return items;
	}

	/// <summary>Parses a single typed LSP completion-item payload.</summary>
	/// <param name="itemPayload">The typed completion-item payload.</param>
	/// <param name="priorityRank">The zero-based protocol ordering rank used for the priority hint.</param>
	/// <param name="lineMap">The line map of the document content for resolving text-edit offsets.</param>
	/// <param name="resolveAsync">An optional lazy-resolve callback.</param>
	/// <param name="command">
	/// What the item's command comes to, or the default value to drop the command. A client edit that the profile
	/// built from the command takes the place of the item's own edit, and a command that the server executes becomes
	/// the item's command.
	/// </param>
	/// <param name="omittedInsertTextFormat">
	/// The format the item takes when the payload names none, or <see langword="null"/> for plain text.
	/// A resolve passes the format of the listed item, so a resolved payload that omits the format leaves it as listed.
	/// </param>
	/// <returns>The parsed completion item, or <see langword="null"/> when the payload has no usable label.</returns>
	/// <remarks>
	/// A payload that names no kind leaves the kind of the item unset, so the merge of a resolved item tells a kind
	/// the server named from one it left out, as it does for the insert-text mode.
	/// </remarks>
	internal static CompletionItem? ParseItem(
		Protocol.CompletionItemPayload itemPayload,
		int priorityRank,
		TextLineMap lineMap,
		Func<CancellationToken, Task<CompletionItem>>? resolveAsync = null,
		CompletionCommandResult command = default,
		CompletionInsertTextFormat? omittedInsertTextFormat = null
	)
	{
		string? label = itemPayload.Label;

		if (string.IsNullOrWhiteSpace(label))
			return null;

		CompletionTextEdit? textEdit = command.Edit?.Edit ?? ExtractTextEdit(itemPayload, lineMap);

		// The edit supersedes the plain insertion text, so an unset value keeps the label fallback
		// while the edit carries the commit text. Insertion and filter text stay null when the payload
		// supplied none, which the shared model treats as the absent state: a later resolve can still
		// adopt the server's richer text (assigning the label itself would pin the fallback).
		// Snippet text passes through verbatim: the insert-text format travels with the item and the
		// consuming host expands the snippet at commit time.
		string? insertText = itemPayload.InsertText;

		CompletionInsertTextFormat insertTextFormat =
			command.Edit?.Format
			?? (
				itemPayload.InsertTextFormat is null
					? omittedInsertTextFormat ?? CompletionInsertTextFormat.PlainText
					: CompletionInsertTextFormatConversion.FromProtocol(itemPayload.InsertTextFormat)
			);

		// An absent mode stays unset, so the merge of a resolved item tells a mode the server named from one it left out. The text of a client edit
		// carries the indentation the server wrote, so it keeps its whitespace.
		CompletionInsertTextMode? insertTextMode = command.Edit is not null
			? CompletionInsertTextMode.AsIs
			: CompletionInsertTextModeConversion.FromProtocol(itemPayload.InsertTextMode);

		string? detail = BuildDetail(itemPayload);
		MarkupContent? description = BuildDescription(itemPayload);

		// The protocol kind maps one-to-one through the shared taxonomy; an out-of-range value maps to the presentation fallback
		// (Generic), and a missing one stays unset, so a resolved payload that omits it leaves the kind of the listed item.
		CompletionItemKind? completionKind = itemPayload.Kind is null ? null : CompletionItemKindConversion.FromProtocol(itemPayload.Kind);

		return new(label)
		{
			InsertText = insertText,
			Documentation = description,
			Priority = CompletionPriorityRanker.GetPriority(priorityRank, itemPayload.Preselect == true),
			SortText = itemPayload.SortText,
			IsPreselected = itemPayload.Preselect == true,
			Kind = completionKind,
			Detail = detail,
			LabelDetails = BuildLabelDetails(itemPayload.LabelDetails),
			FilterText = itemPayload.FilterText,
			ResolveCallback = resolveAsync,
			TextEdit = textEdit,
			InsertTextFormat = insertTextFormat,
			InsertTextMode = insertTextMode,
			Tags = CompletionItemTagConversion.FromProtocol(itemPayload),
			CommitCharacters = BuildCommitCharacters(itemPayload.CommitCharacters),
			AdditionalTextEdits = BuildAdditionalEdits(itemPayload.AdditionalTextEdits, lineMap),
			Command = command.Command,
			// A server sends the additional edits and the command of an item with the resolved item, which the resolve callback returns merged.
			ResolveBeforeCommit = true,
		};
	}

	private static CompletionTextEdit? ExtractTextEdit(Protocol.CompletionItemPayload itemPayload, TextLineMap lineMap)
	{
		if (itemPayload.TextEdit is not { } textEditPayload)
			return null;

		return ParseTextEdit(textEditPayload, lineMap);
	}

	private static CompletionTextEdit? ParseTextEdit(Protocol.CompletionTextEditPayload textEditPayload, TextLineMap lineMap)
	{
		switch (textEditPayload)
		{
			case Protocol.CompletionRangeTextEditPayload rangeEdit:
				return TryParseRange(rangeEdit.Range, lineMap, out TextRange range) ? new(range, newText: rangeEdit.NewText) : null;

			case Protocol.CompletionInsertReplaceTextEditPayload insertReplaceEdit:
				if (
					!TryParseRange(insertReplaceEdit.Insert, lineMap, out TextRange insertRange)
					|| !TryParseRange(insertReplaceEdit.Replace, lineMap, out TextRange replaceRange)
				)
				{
					return null;
				}

				// A pair whose replace range does not share the insert range's start violates the shared
				// edit relation but still carries the server's replacement; degrade to a replace-range
				// edit instead of dropping the edit and inserting the plain text at the caret.
				return CompletionTextEdit.TryCreate(
					insertRange,
					replaceRange,
					newText: insertReplaceEdit.NewText,
					edit: out CompletionTextEdit insertReplaceTextEdit
				)
					? insertReplaceTextEdit
					: new CompletionTextEdit(replaceRange, newText: insertReplaceEdit.NewText);

			default:
				return null;
		}
	}

	internal static bool TryParseRange(Protocol.RangePayload rangePayload, TextLineMap lineMap, out TextRange range)
	{
		range = default;

		// Reject an inverted range on the raw protocol coordinates first: clamping the line and
		// character values would collapse the endpoints and hide the inversion.
		if (rangePayload.IsReversed)
			return false;

		if (
			!TryResolveOffset(rangePayload.Start, lineMap, out int startOffset)
			|| !TryResolveOffset(rangePayload.End, lineMap, out int endOffset)
			|| endOffset < startOffset
		)
		{
			return false;
		}

		range = TextRange.FromBounds(startOffset, endOffset);
		return true;
	}

	private static bool TryResolveOffset(Protocol.PositionPayload position, TextLineMap lineMap, out int offset)
	{
		offset = 0;

		// A line beyond the document is dropped instead of clamped: a stale item's edit target does
		// not exist, and clamping would commit its text at the wrong place; the item stays usable
		// through its label/insert text at the caret. Characters beyond the line length are clamped
		// because the end-of-line target still exists.
		if (position.Line < 0 || position.Character < 0 || position.Line >= lineMap.LineCount)
			return false;

		offset = lineMap.GetOffset(position.Line, position.Character);
		return true;
	}

	private static bool ItemNeedsResolve(CompletionItem item, Protocol.CompletionItemPayload itemPayload)
	{
		return string.IsNullOrEmpty(item.Detail)
			|| item.Documentation is null
			// A server can signal resolve-only additions (such as an auto-import additional edit) through the
			// item's opaque data member; request resolve for such an item even when detail and documentation are
			// already present, or the additions would never arrive for an item that carries no additional edits yet.
			|| (HasResolveData(itemPayload) && item.AdditionalTextEdits.Count == 0);
	}

	private static bool HasResolveData(Protocol.CompletionItemPayload itemPayload)
	{
		return itemPayload.ExtensionData is { Count: > 0 } extensionData
			&& extensionData.TryGetValue("data", out JsonElement data)
			&& data.ValueKind is not JsonValueKind.Null and not JsonValueKind.Undefined;
	}

	/// <summary>
	/// Maps the protocol commit characters into the shared list, dropping <see langword="null"/> entries:
	/// the shared model rejects a <see langword="null"/> entry because it can never match a typed character,
	/// and a malformed payload must degrade instead of failing the whole completion request.
	/// </summary>
	private static List<string> BuildCommitCharacters(IReadOnlyList<string>? commitCharacters)
	{
		if (commitCharacters is null || commitCharacters.Count == 0)
			return [];

		var mapped = new List<string>(commitCharacters.Count);

		foreach (string character in commitCharacters)
		{
			if (character is not null)
				mapped.Add(character);
		}

		return mapped;
	}

	/// <summary>Resolves the protocol additional text edits into offset-based edits.</summary>
	/// <remarks>
	/// A malformed entry is skipped individually - the item and its other edits stay usable,
	/// matching the primary-edit contract.
	/// </remarks>
	private static List<CompletionTextEdit> BuildAdditionalEdits(IReadOnlyList<Protocol.TextEditPayload>? additionalTextEdits, TextLineMap lineMap)
	{
		if (additionalTextEdits is null || additionalTextEdits.Count == 0)
			return [];

		var edits = new List<CompletionTextEdit>(additionalTextEdits.Count);

		foreach (Protocol.TextEditPayload edit in additionalTextEdits)
		{
			// An entry whose range cannot be resolved or that misses its replacement text is dropped
			// individually, so one malformed side effect cannot fail the whole completion item.
			if (edit.Range is not { } range || edit.NewText is null || !TryParseRange(range, lineMap, out TextRange textRange))
				continue;

			edits.Add(new CompletionTextEdit(textRange, newText: edit.NewText));
		}

		return edits;
	}

	private static string? BuildDetail(Protocol.CompletionItemPayload itemPayload) => OptionalTextNormalizer.Normalize(itemPayload.Detail);

	private static CompletionLabelDetails? BuildLabelDetails(Protocol.CompletionItemLabelDetailsPayload? payload) =>
		payload is { } details ? new CompletionLabelDetails { Detail = details.Detail, Description = details.Description } : null;

	private static MarkupContent? BuildDescription(Protocol.CompletionItemPayload itemPayload) =>
		MarkupContentParser.Parse(itemPayload.Documentation);
}
