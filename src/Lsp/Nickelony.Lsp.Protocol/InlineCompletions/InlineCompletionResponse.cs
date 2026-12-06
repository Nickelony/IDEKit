using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Represents a <c>textDocument/inlineCompletion</c> response, which arrives as an item array
/// or as an <c>InlineCompletionList</c>.
/// </summary>
/// <remarks>
/// A JSON <see langword="null"/> response deserializes to a <see langword="null"/> response.
/// A response that is neither an array nor a list with an <c>items</c> array, an item that is no object, and an item
/// that does not bind are skipped with a warning, so one malformed item does not drop the others. A JSON
/// <see langword="null"/> item is skipped without one, as in the other lists.
/// </remarks>
[JsonConverter(typeof(InlineCompletionResponseJsonConverter))]
public sealed class InlineCompletionResponse
{
	/// <summary>Creates a response that holds a read-only copy of the suggestions.</summary>
	/// <param name="items">
	/// The suggestions returned by the server, or <see langword="null"/> for none, which reads as an empty list.
	/// </param>
	public InlineCompletionResponse(IReadOnlyList<InlineCompletionItemPayload>? items) => Items = items is null ? [] : Array.AsReadOnly([.. items]);

	/// <summary>
	/// The suggestions returned by the server, which is an empty list when the response carried none.
	/// </summary>
	public IReadOnlyList<InlineCompletionItemPayload> Items { get; }
}
