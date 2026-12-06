using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Nickelony.Lsp.Protocol.Tests;

[TestClass]
public sealed class InlineCompletionPayloadTests
{
	[TestMethod]
	public void Deserialize_ReadsAnItemArrayWithAStringAndASnippetAndARange()
	{
		InlineCompletionResponse? response = WireJsonTestHelpers.Deserialize<InlineCompletionResponse>(
			"""
			[
			  { "insertText": "print(x)", "range": { "start": { "line": 1, "character": 2 }, "end": { "line": 1, "character": 5 } } },
			  { "insertText": { "kind": "snippet", "value": "for ${1:i} = 1, ${2:n} do\n\t$0\nend" }, "filterText": "for" }
			]
			"""
		);

		Assert.IsNotNull(response);
		Assert.HasCount(2, response.Items);

		Assert.AreEqual(new InlineCompletionInsertTextPayload("print(x)", IsSnippet: false), response.Items[0].InsertText);
		Assert.AreEqual(new RangePayload(new PositionPayload(1, 2), new PositionPayload(1, 5)), response.Items[0].Range);

		Assert.IsTrue(response.Items[1].InsertText!.IsSnippet);
		Assert.AreEqual("for ${1:i} = 1, ${2:n} do\n\t$0\nend", response.Items[1].InsertText!.Value);
		Assert.AreEqual("for", response.Items[1].FilterText);
		Assert.IsNull(response.Items[1].Range);
	}

	[TestMethod]
	public void Deserialize_ReadsAnInlineCompletionList()
	{
		InlineCompletionResponse? response = WireJsonTestHelpers.Deserialize<InlineCompletionResponse>(
			"""{ "items": [ { "insertText": "a" }, { "insertText": "b" } ] }"""
		);

		Assert.IsNotNull(response);
		Assert.AreSequenceEqual(["a", "b"], response.Items.Select(item => item.InsertText!.Value));
	}

	[TestMethod]
	public void Deserialize_NullResponse_IsNull() =>
		Assert.IsNull(JsonSerializer.Deserialize<InlineCompletionResponse>("null", LspSerialization.ForPayloads()));

	[TestMethod]
	public void Deserialize_AListWithoutItemsAndAScalarAreEmpty()
	{
		Assert.IsEmpty(WireJsonTestHelpers.Deserialize<InlineCompletionResponse>("""{ "other": 1 }""")!.Items);
		Assert.IsEmpty(WireJsonTestHelpers.Deserialize<InlineCompletionResponse>("5")!.Items);
	}

	[TestMethod]
	public void Response_RejectsMissingItems() => Assert.ThrowsExactly<ArgumentNullException>(() => new InlineCompletionResponse(null!));

	[TestMethod]
	public void Deserialize_AMalformedItemIsSkippedAndTheOthersStay()
	{
		InlineCompletionResponse response = WireJsonTestHelpers.Deserialize<InlineCompletionResponse>(
			"""[ 5, null, { "insertText": "a" }, { "insertText": 7 } ]"""
		)!;

		// The numeric insert text reads as no text, and the item stays for a parser that skips it.
		Assert.AreSequenceEqual(["a"], response.Items.Where(item => item.InsertText is not null).Select(item => item.InsertText!.Value));
	}

	[TestMethod]
	public void ForMessages_AnItemThatIsNoObject_IsSkippedWithAWarningAndANullItemWithout()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);
		JsonSerializerOptions options = LspSerialization.ForMessages(logger);

		InlineCompletionResponse? withNull = JsonSerializer.Deserialize<InlineCompletionResponse>("""[ null, { "insertText": "a" } ]""", options);

		Assert.HasCount(1, withNull!.Items);
		Assert.IsFalse(logger.HasEntryAtLeast(LogLevel.Warning), string.Join(Environment.NewLine, logger.Logs));

		InlineCompletionResponse? withNumber = JsonSerializer.Deserialize<InlineCompletionResponse>("""[ 5, { "insertText": "a" } ]""", options);

		Assert.HasCount(1, withNumber!.Items);
		Assert.IsTrue(logger.HasEntryAtLeast(LogLevel.Warning), "A non-object item is reported to the logger of the options.");
	}

	[TestMethod]
	public void Serialize_WritesTheParametersWithTheTriggerKindAsANumber()
	{
		var parameters = new InlineCompletionParams(
			new TextDocumentIdentifier("file:///a.lua"),
			new PositionPayload(3, 4),
			new InlineCompletionContextPayload(InlineCompletionTriggerKind.Automatic)
		);

		JsonElement json = JsonSerializer.SerializeToElement(parameters, LspSerialization.ForPayloads());

		Assert.AreEqual(3, json.GetProperty("position").GetProperty("line").GetInt32());
		Assert.AreEqual(2, json.GetProperty("context").GetProperty("triggerKind").GetInt32());
		Assert.AreEqual("file:///a.lua", json.GetProperty("textDocument").GetProperty("uri").GetString());
	}

	[TestMethod]
	public void Serialize_AnInsertTextWritesAStringOrASnippetObject()
	{
		string plain = JsonSerializer.Serialize(
			new InlineCompletionItemPayload { InsertText = new InlineCompletionInsertTextPayload("x", IsSnippet: false) },
			LspSerialization.ForPayloads()
		);

		string snippet = JsonSerializer.Serialize(
			new InlineCompletionItemPayload { InsertText = new InlineCompletionInsertTextPayload("x$0", IsSnippet: true) },
			LspSerialization.ForPayloads()
		);

		Assert.AreEqual("""{"insertText":"x"}""", plain);
		Assert.AreEqual("""{"insertText":{"kind":"snippet","value":"x$0"}}""", snippet);
	}
}
