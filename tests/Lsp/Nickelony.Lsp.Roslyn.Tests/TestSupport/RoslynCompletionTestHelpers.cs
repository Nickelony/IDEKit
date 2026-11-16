using System.Text.Json;

namespace Nickelony.Lsp.Roslyn.Tests;

/// <summary>
/// The answers of the Roslyn language server to <c>textDocument/completion</c> and <c>completionItem/resolve</c>
/// for two completions whose change is more than the word typed: the body of an override, and the <c>async</c>
/// that an <c>await</c> needs in its method.
/// </summary>
/// <remarks>
/// The answers are the ones a real server sent, cut down to one item.
/// The listed item carries the edit of the typed word and nothing else, and the resolved item carries the whole
/// change as the command <c>roslyn.client.completionComplexEdit</c>, whose arguments are the document, the edit,
/// whether its text is a snippet, and the offset of the caret in the document the edit produces, or <c>-1</c> for none.
/// </remarks>
internal static class RoslynCompletionTestHelpers
{
	/// <summary>
	/// The source of the override case: the caret stands after <c>override </c> in a class that derives
	/// from <c>Base</c>.
	/// </summary>
	internal const string OverrideSource =
		"class Base\r\n{\r\n    public virtual string Describe() => \"x\";\r\n    public virtual void Run(int count) { }\r\n}\r\n\r\nclass Derived : Base\r\n{\r\n    override \r\n}\r\n";

	/// <summary>The offset of the caret in <see cref="OverrideSource"/>: line 8, character 13.</summary>
	internal const int OverrideCaret = 148;

	/// <summary>
	/// The source of the await case: the caret stands after <c>awai</c> in a method that is not async.
	/// </summary>
	internal const string AwaitSource =
		"using System.Threading.Tasks;\r\nclass C\r\n{\r\n    Task<int> Get() => Task.FromResult(1);\r\n    void M()\r\n    {\r\n        var x = awai\r\n    }\r\n}\r\n";

	/// <summary>The offset of the caret in <see cref="AwaitSource"/>: line 6, character 20.</summary>
	internal const int AwaitCaret = 128;

	/// <summary>The document text the override completion produces.</summary>
	internal const string OverrideResult =
		"class Base\r\n{\r\n    public virtual string Describe() => \"x\";\r\n    public virtual void Run(int count) { }\r\n}\r\n\r\nclass Derived : Base\r\n{\r\n    public override global::System.String Describe()\r\n    {\r\n        return base.Describe();\r\n    }\r\n}\r\n";

	/// <summary>The document text the await completion produces.</summary>
	internal const string AwaitResult =
		"using System.Threading.Tasks;\r\nclass C\r\n{\r\n    Task<int> Get() => Task.FromResult(1);\r\n    async Task M()\r\n    {\r\n        var x = await\r\n    }\r\n}\r\n";

	/// <summary>
	/// The offset of the caret in <see cref="OverrideResult"/>, which the server names:
	/// after <c>return base.Describe();</c>.
	/// </summary>
	internal const int OverrideResultCaret = 227;

	/// <summary>The list answer for the override case, with the document's URI in the data of the items.</summary>
	/// <param name="documentUri">The URI the server names the document by.</param>
	internal static JsonElement OverrideList(string documentUri)
	{
		return Parse(
			"""
			{ "isIncomplete": true,
			  "itemDefaults": { "commitCharacters": [], "insertTextMode": 1,
			    "editRange": { "start": { "line": 8, "character": 13 }, "end": { "line": 8, "character": 13 } },
			    "data": { "ResultId": 0, "TextDocument": { "uri": "{uri}" } } },
			  "items": [ { "label": "Describe()", "kind": 2, "sortText": "0000Describe", "filterText": "Describe", "insertTextFormat": 1, "textEditText": "" } ] }
			""",

			documentUri
		);
	}

	/// <summary>The resolved item for the override case.</summary>
	/// <param name="documentUri">The URI the server names the document by.</param>
	internal static JsonElement OverrideResolved(string documentUri)
	{
		return Parse(
			"""
			{ "label": "Describe()", "kind": 2,
			  "documentation": { "kind": "markdown", "value": "```csharp\r\nstring Base.Describe()\r\n```\r\n" },
			  "sortText": "0000Describe", "filterText": "Describe", "insertTextFormat": 1,
			  "textEdit": { "range": { "start": { "line": 8, "character": 13 }, "end": { "line": 8, "character": 13 } }, "newText": "" },
			  "textEditText": "",
			  "command": { "title": "CompleteComplexEditCommand", "command": "roslyn.client.completionComplexEdit", "arguments": [
			    { "uri": "{uri}" },
			    { "range": { "start": { "line": 8, "character": 4 }, "end": { "line": 8, "character": 13 } },
			      "newText": "public override global::System.String Describe()\r\n    {\r\n        return base.Describe();\r\n    }" },
			    false,
			    227 ] },
			  "data": { "ResultId": 0, "TextDocument": { "uri": "{uri}" } } }
			""",

			documentUri
		);
	}

	/// <summary>The list answer for the await case.</summary>
	/// <param name="documentUri">The URI the server names the document by.</param>
	internal static JsonElement AwaitList(string documentUri)
	{
		return Parse(
			"""
			{ "isIncomplete": false,
			  "itemDefaults": { "commitCharacters": [" ", "(", ".", ";"], "insertTextMode": 1,
			    "editRange": { "start": { "line": 6, "character": 16 }, "end": { "line": 6, "character": 20 } },
			    "data": { "ResultId": 0, "TextDocument": { "uri": "{uri}" } } },
			  "items": [ { "label": "await", "kind": 14, "sortText": "0001", "insertTextFormat": 1, "textEditText": "awai" } ] }
			""",

			documentUri
		);
	}

	/// <summary>The resolved item for the await case.</summary>
	/// <param name="documentUri">The URI the server names the document by.</param>
	internal static JsonElement AwaitResolved(string documentUri)
	{
		return Parse(
			"""
			{ "label": "await", "kind": 14,
			  "documentation": { "kind": "markdown", "value": "await Keyword  \r\nAsynchronously waits for the task to finish\\." },
			  "sortText": "0001", "insertTextFormat": 1,
			  "textEdit": { "range": { "start": { "line": 6, "character": 16 }, "end": { "line": 6, "character": 20 } }, "newText": "awai" },
			  "textEditText": "awai",
			  "command": { "title": "CompleteComplexEditCommand", "command": "roslyn.client.completionComplexEdit", "arguments": [
			    { "uri": "{uri}" },
			    { "range": { "start": { "line": 4, "character": 4 }, "end": { "line": 6, "character": 20 } },
			      "newText": "async Task M()\r\n    {\r\n        var x = await" },
			    false,
			    -1 ] },
			  "data": { "ResultId": 0, "TextDocument": { "uri": "{uri}" } } }
			""",

			documentUri
		);
	}

	/// <summary>Reads the arguments of the command of a resolved item.</summary>
	/// <param name="resolved">The resolved item as the server sent it.</param>
	internal static IReadOnlyList<JsonElement> ArgumentsOf(JsonElement resolved) =>
		[.. resolved.GetProperty("command").GetProperty("arguments").EnumerateArray().Select(static argument => argument.Clone())];

	private static JsonElement Parse(string template, string documentUri)
	{
		using var document = JsonDocument.Parse(template.Replace("{uri}", documentUri, StringComparison.Ordinal));
		return document.RootElement.Clone();
	}
}
