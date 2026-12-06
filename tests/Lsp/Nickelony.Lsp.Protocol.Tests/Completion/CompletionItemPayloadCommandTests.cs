using System.Text.Json;

namespace Nickelony.Lsp.Protocol.Tests;

/// <summary>Covers the command of a completion item, which a server sends with the resolved item.</summary>
[TestClass]
public sealed class CompletionItemPayloadCommandTests
{
	// The resolved item of the override completion "Describe()" as the Roslyn language server answered it: the item's own edit changes nothing, and
	// the command carries the whole change as its arguments - the document, the edit, whether the text is a snippet, and the caret offset.
	private const string ResolvedOverride = """
		{
		  "label": "Describe()",
		  "kind": 2,
		  "documentation": { "kind": "markdown", "value": "```csharp\r\nstring Base.Describe()\r\n```\r\n" },
		  "sortText": "0000Describe",
		  "filterText": "Describe",
		  "insertTextFormat": 1,
		  "textEdit": { "range": { "start": { "line": 8, "character": 13 }, "end": { "line": 8, "character": 13 } }, "newText": "" },
		  "textEditText": "",
		  "command": {
		    "title": "CompleteComplexEditCommand",
		    "command": "roslyn.client.completionComplexEdit",
		    "arguments": [
		      { "uri": "file:///C:/Work/Probe.cs" },
		      {
		        "range": { "start": { "line": 8, "character": 4 }, "end": { "line": 8, "character": 13 } },
		        "newText": "public override global::System.String Describe()\r\n    {\r\n        return base.Describe();\r\n    }"
		      },
		      false,
		      227
		    ]
		  },
		  "data": { "ResultId": 0, "TextDocument": { "uri": "file:///C:/Work/Probe.cs" } }
		}
		""";

	[TestMethod]
	public void Deserialize_ItemWithACommand_ReadsTheNameTheTitleAndTheArgumentsInOrder()
	{
		CompletionItemPayload? item = JsonSerializer.Deserialize<CompletionItemPayload>(ResolvedOverride);

		Assert.IsNotNull(item);

		CommandPayload command = item.Command ?? throw new InvalidOperationException("The item has no command.");

		Assert.AreEqual("roslyn.client.completionComplexEdit", command.Command);
		Assert.AreEqual("CompleteComplexEditCommand", command.Title);

		IReadOnlyList<JsonElement> arguments = command.Arguments ?? throw new InvalidOperationException("The command has no arguments.");

		Assert.HasCount(4, arguments);
		Assert.AreEqual("file:///C:/Work/Probe.cs", arguments[0].GetProperty("uri").GetString());
		Assert.AreEqual(4, arguments[1].GetProperty("range").GetProperty("start").GetProperty("character").GetInt32());
		Assert.AreEqual(JsonValueKind.False, arguments[2].ValueKind);
		Assert.AreEqual(227, arguments[3].GetInt32());
	}

	[TestMethod]
	public void Deserialize_ItemWithACommand_LeavesTheCommandOutOfTheExtensionData()
	{
		CompletionItemPayload? item = JsonSerializer.Deserialize<CompletionItemPayload>(ResolvedOverride);

		Assert.IsNotNull(item);
		Assert.IsNotNull(item.Data);
		Assert.IsNotNull(item.ExtensionData);
		Assert.IsFalse(item.ExtensionData.ContainsKey("command"));
		Assert.IsFalse(item.ExtensionData.ContainsKey("data"));
	}

	[TestMethod]
	public void Deserialize_ItemWithoutACommand_HasNone()
	{
		CompletionItemPayload? item = JsonSerializer.Deserialize<CompletionItemPayload>("""{ "label": "print" }""");

		Assert.IsNotNull(item);
		Assert.IsNull(item.Command);
	}

	[TestMethod]
	public void Serialize_ItemWithACommand_WritesTheCommandBackForTheResolveRequest()
	{
		CompletionItemPayload? item = JsonSerializer.Deserialize<CompletionItemPayload>(ResolvedOverride);

		using var written = JsonDocument.Parse(JsonSerializer.Serialize(item));

		JsonElement command = written.RootElement.GetProperty("command");

		Assert.AreEqual("roslyn.client.completionComplexEdit", command.GetProperty("command").GetString());
		Assert.AreEqual(4, command.GetProperty("arguments").GetArrayLength());
		Assert.AreEqual(227, command.GetProperty("arguments")[3].GetInt32());
	}

	[TestMethod]
	public void Serialize_ItemWithoutACommand_WritesNoCommandMember()
	{
		CompletionItemPayload? item = JsonSerializer.Deserialize<CompletionItemPayload>("""{ "label": "print" }""");

		using var written = JsonDocument.Parse(JsonSerializer.Serialize(item));

		Assert.IsFalse(written.RootElement.TryGetProperty("command", out _));
	}
}
