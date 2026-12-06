using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Represents a completion response that may arrive either as an item array or as an LSP completion list.
/// </summary>
/// <remarks>
/// <para>
/// The wire distinctions are preserved: an absent or JSON <see langword="null"/> <c>items</c>
/// property leaves <see cref="Items"/> as <see langword="null"/>, an empty list yields an empty collection, and a JSON
/// <see langword="null"/> response deserializes to a <see langword="null"/> response.
/// </para>
/// <para>
/// Reading a completion list folds its <c>itemDefaults</c> into each item: <c>commitCharacters</c>,
/// <c>insertTextFormat</c>, <c>insertTextMode</c>, <c>data</c>, and <c>editRange</c> as a
/// <see cref="CompletionItemPayload.TextEdit"/> that is built from the <c>textEditText</c> of the item, or its
/// <c>label</c> when it has no <c>textEditText</c>. An item's own non-<see langword="null"/> member wins. A member
/// of an item can therefore hold a value that the server never sent in that item, for example a
/// <see cref="CompletionItemPayload.TextEdit"/> that the server did not send as <c>textEdit</c>. An item array has
/// no defaults to fold.
/// </para>
/// </remarks>
[JsonConverter(typeof(CompletionResponseJsonConverter))]
public sealed class CompletionResponse
{
	/// <param name="items">The completion items returned by the server, when any were provided.</param>
	/// <param name="isIncomplete">Whether the server marked the completion list as incomplete.</param>
	public CompletionResponse(IReadOnlyList<CompletionItemPayload>? items, bool isIncomplete = false)
	{
		Items = items is null ? null : Array.AsReadOnly([.. items]);
		IsIncomplete = isIncomplete;
	}

	/// <summary>
	/// The completion items returned by the server, or <see langword="null"/> when the response carried no items array.
	/// </summary>
	/// <remarks>
	/// The returned list is a defensive read-only snapshot.
	/// </remarks>
	public IReadOnlyList<CompletionItemPayload>? Items { get; }

	/// <summary>Whether the server marked the completion list as incomplete.</summary>
	public bool IsIncomplete { get; }
}
