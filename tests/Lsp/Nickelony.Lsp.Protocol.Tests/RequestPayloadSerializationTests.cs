using System.Text.Json;

namespace Nickelony.Lsp.Protocol.Tests;

/// <summary>
/// Pins the wire shape of the outbound request and notification payloads: the JSON property names
/// a language server receives, nested member shapes, and the omission of optional members.
/// </summary>
[TestClass]
public sealed class RequestPayloadSerializationTests
{
	[TestMethod]
	public void Serialize_CompletionParams_UsesSpecPropertyNamesAndOmitsAbsentTriggerCharacter()
	{
		JsonElement element = JsonSerializer.SerializeToElement(
			new CompletionParams(
				new TextDocumentIdentifier("file:///workspace/test.ext"),
				new PositionPayload(3, 5),
				new CompletionContextPayload(CompletionTriggerKind.Invoked)
			)
		);

		Assert.AreEqual("file:///workspace/test.ext", element.GetProperty("textDocument").GetProperty("uri").GetString());

		JsonElement position = element.GetProperty("position");

		Assert.AreEqual(3, position.GetProperty("line").GetInt32());
		Assert.AreEqual(5, position.GetProperty("character").GetInt32());

		JsonElement context = element.GetProperty("context");

		Assert.AreEqual((int)CompletionTriggerKind.Invoked, context.GetProperty("triggerKind").GetInt32());
		Assert.IsFalse(context.TryGetProperty("triggerCharacter", out _), "A null trigger character must be omitted.");
	}

	[TestMethod]
	public void Serialize_CompletionParams_WritesTriggerCharacterWhenPresent()
	{
		JsonElement element = JsonSerializer.SerializeToElement(
			new CompletionParams(
				new TextDocumentIdentifier("file:///workspace/test.ext"),
				new PositionPayload(0, 0),
				new CompletionContextPayload(CompletionTriggerKind.TriggerCharacter, TriggerCharacter: ".")
			)
		);

		Assert.AreEqual(".", element.GetProperty("context").GetProperty("triggerCharacter").GetString());
	}

	[TestMethod]
	public void Serialize_DocumentFormattingParams_UsesSpecPropertyNames()
	{
		JsonElement element = JsonSerializer.SerializeToElement(
			new DocumentFormattingParams(
				new TextDocumentIdentifier("file:///workspace/test.ext"),
				new FormattingOptionsPayload(TabSize: 4, InsertSpaces: true)
			)
		);

		JsonElement options = element.GetProperty("options");

		Assert.AreEqual(4, options.GetProperty("tabSize").GetInt32());
		Assert.IsTrue(options.GetProperty("insertSpaces").GetBoolean());
	}

	[TestMethod]
	public void Serialize_DocumentRangeFormattingParams_UsesSpecPropertyNames()
	{
		JsonElement element = JsonSerializer.SerializeToElement(
			new DocumentRangeFormattingParams(
				new TextDocumentIdentifier("file:///workspace/test.ext"),
				new RangePayload(new PositionPayload(1, 2), new PositionPayload(3, 4)),
				new FormattingOptionsPayload(TabSize: 2, InsertSpaces: false)
			)
		);

		Assert.AreEqual("file:///workspace/test.ext", element.GetProperty("textDocument").GetProperty("uri").GetString());
		Assert.AreEqual(1, element.GetProperty("range").GetProperty("start").GetProperty("line").GetInt32());
		Assert.AreEqual(4, element.GetProperty("range").GetProperty("end").GetProperty("character").GetInt32());
		Assert.AreEqual(2, element.GetProperty("options").GetProperty("tabSize").GetInt32());
	}

	[TestMethod]
	public void Serialize_DocumentOnTypeFormattingParams_NamesTheTypedCharacterCh()
	{
		JsonElement element = JsonSerializer.SerializeToElement(
			new DocumentOnTypeFormattingParams(
				TextDocument: new TextDocumentIdentifier("file:///workspace/test.ext"),
				Position: new PositionPayload(5, 6),
				TriggerCharacter: "}",
				Options: new FormattingOptionsPayload(TabSize: 4, InsertSpaces: true)
			)
		);

		Assert.AreEqual("}", element.GetProperty("ch").GetString());
		Assert.AreEqual(6, element.GetProperty("position").GetProperty("character").GetInt32());
		Assert.IsFalse(element.TryGetProperty("character", out _));
	}

	[TestMethod]
	public void Serialize_FormattingOptionsPayload_LeavesTheOptionalOptionsOutWhenTheyAreNull()
	{
		JsonElement options = JsonSerializer.SerializeToElement(new FormattingOptionsPayload(TabSize: 4, InsertSpaces: true));

		Assert.IsFalse(options.TryGetProperty("trimTrailingWhitespace", out _));
		Assert.IsFalse(options.TryGetProperty("insertFinalNewline", out _));
		Assert.IsFalse(options.TryGetProperty("trimFinalNewlines", out _));
	}

	[TestMethod]
	public void Serialize_FormattingOptionsPayload_WritesTheOptionalOptionsThatAreSet()
	{
		JsonElement options = JsonSerializer.SerializeToElement(
			new FormattingOptionsPayload(TabSize: 4, InsertSpaces: false)
			{
				TrimTrailingWhitespace = true,
				InsertFinalNewline = false,
				TrimFinalNewlines = true,
			}
		);

		Assert.IsTrue(options.GetProperty("trimTrailingWhitespace").GetBoolean());
		Assert.IsFalse(options.GetProperty("insertFinalNewline").GetBoolean());
		Assert.IsTrue(options.GetProperty("trimFinalNewlines").GetBoolean());
	}

	[TestMethod]
	public void Serialize_ReferenceParams_UsesSpecPropertyNames()
	{
		JsonElement element = JsonSerializer.SerializeToElement(
			new ReferenceParams(
				new TextDocumentIdentifier("file:///workspace/test.ext"),
				new PositionPayload(0, 1),
				new ReferenceContextPayload(IncludeDeclaration: true)
			)
		);

		Assert.AreEqual("file:///workspace/test.ext", element.GetProperty("textDocument").GetProperty("uri").GetString());
		Assert.IsTrue(element.GetProperty("context").GetProperty("includeDeclaration").GetBoolean());
	}

	[TestMethod]
	public void Serialize_RenameParams_UsesSpecPropertyNames()
	{
		JsonElement element = JsonSerializer.SerializeToElement(
			new RenameParams(new TextDocumentIdentifier("file:///workspace/test.ext"), new PositionPayload(2, 3), NewName: "renamed")
		);

		Assert.AreEqual("renamed", element.GetProperty("newName").GetString());
		Assert.AreEqual(2, element.GetProperty("position").GetProperty("line").GetInt32());
	}

	[TestMethod]
	public void Serialize_TextDocumentPositionAndSymbolParams_UseSpecPropertyNames()
	{
		JsonElement positionElement = JsonSerializer.SerializeToElement(
			new TextDocumentPositionParams(new TextDocumentIdentifier("file:///workspace/test.ext"), new PositionPayload(7, 8))
		);

		Assert.AreEqual(7, positionElement.GetProperty("position").GetProperty("line").GetInt32());
		Assert.AreEqual(8, positionElement.GetProperty("position").GetProperty("character").GetInt32());

		JsonElement symbolElement = JsonSerializer.SerializeToElement(
			new DocumentSymbolParams(new TextDocumentIdentifier("file:///workspace/test.ext"))
		);

		Assert.AreEqual("file:///workspace/test.ext", symbolElement.GetProperty("textDocument").GetProperty("uri").GetString());
	}

	[TestMethod]
	public void Serialize_FoldingRangeParams_UseSpecPropertyNames()
	{
		JsonElement element = JsonSerializer.SerializeToElement(new FoldingRangeParams(new TextDocumentIdentifier("file:///workspace/test.ext")));
		Assert.AreEqual("file:///workspace/test.ext", element.GetProperty("textDocument").GetProperty("uri").GetString());
	}

	[TestMethod]
	public void Serialize_SemanticTokensParams_UseSpecPropertyNames()
	{
		JsonElement fullElement = JsonSerializer.SerializeToElement(
			new SemanticTokensParams(new TextDocumentIdentifier("file:///workspace/test.ext"))
		);

		Assert.AreEqual("file:///workspace/test.ext", fullElement.GetProperty("textDocument").GetProperty("uri").GetString());
	}

	[TestMethod]
	public void Serialize_CodeActionParams_UsesSpecPropertyNamesAndNestedRange()
	{
		JsonElement element = JsonSerializer.SerializeToElement(
			new CodeActionParams(
				new TextDocumentIdentifier("file:///workspace/test.ext"),
				new RangePayload(new PositionPayload(0, 0), new PositionPayload(1, 2)),
				new CodeActionContextPayload([])
			)
		);

		JsonElement range = element.GetProperty("range");

		Assert.AreEqual(1, range.GetProperty("end").GetProperty("line").GetInt32());
		Assert.AreEqual(2, range.GetProperty("end").GetProperty("character").GetInt32());
		Assert.AreEqual(0, element.GetProperty("context").GetProperty("diagnostics").GetArrayLength());
	}

	[TestMethod]
	public void Serialize_DidCloseTextDocumentParams_UsesSpecPropertyNames()
	{
		JsonElement element = JsonSerializer.SerializeToElement(
			new DidCloseTextDocumentParams(new TextDocumentIdentifier("file:///workspace/test.ext"))
		);

		Assert.AreEqual("file:///workspace/test.ext", element.GetProperty("textDocument").GetProperty("uri").GetString());
	}

	[TestMethod]
	public void Serialize_DidSaveTextDocumentParams_WithText_UsesSpecPropertyNames()
	{
		JsonElement element = JsonSerializer.SerializeToElement(
			new DidSaveTextDocumentParams(new TextDocumentIdentifier("file:///workspace/test.ext"), "saved text")
		);

		Assert.AreEqual("file:///workspace/test.ext", element.GetProperty("textDocument").GetProperty("uri").GetString());
		Assert.AreEqual("saved text", element.GetProperty("text").GetString());
	}

	[TestMethod]
	public void Serialize_DidSaveTextDocumentParams_WithoutText_OmitsTheTextMember()
	{
		JsonElement element = JsonSerializer.SerializeToElement(
			new DidSaveTextDocumentParams(new TextDocumentIdentifier("file:///workspace/test.ext"))
		);

		Assert.IsFalse(element.TryGetProperty("text", out _));
	}

	[TestMethod]
	public void Serialize_DidChangeWatchedFilesParams_UsesSpecPropertyNames()
	{
		JsonElement element = JsonSerializer.SerializeToElement(
			new DidChangeWatchedFilesParams([new FileEventPayload("file:///workspace/test.ext", FileChangeType.Changed)])
		);

		JsonElement change = element.GetProperty("changes")[0];

		Assert.AreEqual("file:///workspace/test.ext", change.GetProperty("uri").GetString());
		Assert.AreEqual((int)FileChangeType.Changed, change.GetProperty("type").GetInt32());
	}

	[TestMethod]
	public void Deserialize_RequestPayloads_RoundTripTheirSpecShape()
	{
		CompletionParams completionParams = JsonSerializer.Deserialize<CompletionParams>(
			"""
			{
			  "textDocument": { "uri": "file:///workspace/test.ext" },
			  "position": { "line": 3, "character": 5 },
			  "context": { "triggerKind": 2, "triggerCharacter": "." }
			}
			"""
		);

		Assert.AreEqual("file:///workspace/test.ext", completionParams.TextDocument.Uri);
		Assert.AreEqual(3, completionParams.Position.Line);
		Assert.AreEqual(5, completionParams.Position.Character);
		Assert.IsNotNull(completionParams.Context);
		Assert.AreEqual(CompletionTriggerKind.TriggerCharacter, completionParams.Context.Value.TriggerKind);
		Assert.AreEqual(".", completionParams.Context.Value.TriggerCharacter);
	}
}
