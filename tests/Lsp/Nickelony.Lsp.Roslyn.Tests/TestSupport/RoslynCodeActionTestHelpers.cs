using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Roslyn.Tests;

/// <summary>
/// The answer of the Roslyn language server to <c>textDocument/codeAction</c> for the unused variable of a method,
/// cut down to what the client interprets: a plain quick fix, its fix-all action, and the nested menu "Suppress
/// or configure issues".
/// </summary>
/// <remarks>
/// The shape is the one a real server sent. The two client commands are not in its <c>executeCommandProvider</c>,
/// and their argument is the <c>data</c> of the action. The nested menu lists its actions flat,
/// and the <c>CodeActionPath</c> of each names the groups above it.
/// </remarks>
internal static class RoslynCodeActionTestHelpers
{
	/// <summary>The title of the plain quick fix.</summary>
	internal const string QuickFixTitle = "Remove unused variable";

	/// <summary>The title of the fix-all action of the quick fix.</summary>
	internal const string FixAllTitle = "Fix All: Remove unused variable";

	/// <summary>The title of the nested menu.</summary>
	internal const string NestedMenuTitle = "Suppress or configure issues";

	/// <summary>The source that the actions address.</summary>
	internal const string Source = "class Probe\r\n{\r\n    void M()\r\n    {\r\n        int unused;\r\n    }\r\n}\r\n";

	/// <summary>Returns the response for a document, with the document's URI in the data of every action.</summary>
	/// <param name="documentUri">The URI the server names the document by.</param>
	internal static CodeActionResponse Response(string documentUri)
	{
		string json = Template.Replace("{uri}", documentUri, StringComparison.Ordinal);
		return JsonSerializer.Deserialize<CodeActionResponse>(json) ?? throw new InvalidOperationException("The fixture does not parse.");
	}

	/// <summary>
	/// Applies the edits of a workspace edit to a text, last first, so an earlier edit does not move the range
	/// of a later one.
	/// </summary>
	/// <param name="edit">The edit; every document edit is read as an edit of <paramref name="text"/>.</param>
	/// <param name="text">The text the edit addresses.</param>
	internal static string Apply(WorkspaceEdit edit, string text)
	{
		var lineMap = TextLineMap.Build(text);
		string result = text;

		foreach (TextDocumentEdit documentEdit in edit.DocumentEdits)
		{
			foreach (TextEdit textEdit in documentEdit.TextEdits.OrderByDescending(candidate => candidate.Range.Start))
			{
				Assert.IsTrue(lineMap.TryGetOffsetRange(textEdit.Range, out TextRange offsets));
				result = result.Remove(offsets.Offset, offsets.Length).Insert(offsets.Offset, textEdit.NewText);
			}
		}

		return result;
	}

	private const string Template = """
		[
		  {
		    "title": "Remove unused variable", "kind": "quickfix",
		    "data": { "UniqueIdentifier": "Remove unused variable", "CustomTags": ["RemoveUnusedVariable"],
		      "Range": { "start": { "line": 4, "character": 12 }, "end": { "line": 4, "character": 18 } },
		      "TextDocument": { "uri": "{uri}" }, "CodeActionPath": ["Remove unused variable"], "NestedCodeActions": [] }
		  },
		  {
		    "title": "Fix All: Remove unused variable", "kind": "quickfix",
		    "command": { "title": "Fix All: Remove unused variable", "command": "roslyn.client.fixAllCodeAction", "arguments": [
		      { "UniqueIdentifier": "Fix All: Remove unused variable", "CustomTags": ["RemoveUnusedVariable"],
		        "Range": { "start": { "line": 4, "character": 12 }, "end": { "line": 4, "character": 18 } },
		        "TextDocument": { "uri": "{uri}" }, "CodeActionPath": ["Remove unused variable"],
		        "FixAllFlavors": ["Document", "Project", "Solution", "ContainingMember", "ContainingType"] } ] },
		    "data": { "UniqueIdentifier": "Fix All: Remove unused variable", "CustomTags": ["RemoveUnusedVariable"],
		      "Range": { "start": { "line": 4, "character": 12 }, "end": { "line": 4, "character": 18 } },
		      "TextDocument": { "uri": "{uri}" }, "CodeActionPath": ["Remove unused variable"],
		      "FixAllFlavors": ["Document", "Project", "Solution", "ContainingMember", "ContainingType"] }
		  },
		  {
		    "title": "Suppress or configure issues", "kind": "quickfix",
		    "command": { "title": "Suppress or configure issues", "command": "roslyn.client.nestedCodeAction", "arguments": [
		      { "UniqueIdentifier": "Suppress or configure issues", "CustomTags": [],
		        "Range": { "start": { "line": 4, "character": 12 }, "end": { "line": 4, "character": 18 } },
		        "TextDocument": { "uri": "{uri}" }, "CodeActionPath": ["Suppress or configure issues"],
		        "NestedCodeActions": [
		          { "title": "in Source", "kind": "quickfix",
		            "data": { "UniqueIdentifier": "in Source", "CustomTags": [],
		              "Range": { "start": { "line": 4, "character": 12 }, "end": { "line": 4, "character": 18 } },
		              "TextDocument": { "uri": "{uri}" }, "CodeActionPath": ["Suppress or configure issues", "Suppress CS0168", "in Source"] } },
		          { "title": "Fix All: in Source", "kind": "quickfix",
		            "command": { "title": "Fix All: in Source", "command": "roslyn.client.fixAllCodeAction", "arguments": [
		              { "UniqueIdentifier": "Fix All: in Source", "CustomTags": [],
		                "Range": { "start": { "line": 4, "character": 12 }, "end": { "line": 4, "character": 18 } },
		                "TextDocument": { "uri": "{uri}" }, "CodeActionPath": ["Suppress or configure issues", "Suppress CS0168", "in Source"],
		                "FixAllFlavors": ["Document", "Project"] } ] },
		            "data": { "UniqueIdentifier": "Fix All: in Source", "CustomTags": [],
		              "Range": { "start": { "line": 4, "character": 12 }, "end": { "line": 4, "character": 18 } },
		              "TextDocument": { "uri": "{uri}" }, "CodeActionPath": ["Suppress or configure issues", "Suppress CS0168", "in Source"],
		              "FixAllFlavors": ["Document", "Project"] } },
		          { "title": "None", "kind": "quickfix",
		            "data": { "UniqueIdentifier": "None", "CustomTags": [],
		              "Range": { "start": { "line": 4, "character": 12 }, "end": { "line": 4, "character": 18 } },
		              "TextDocument": { "uri": "{uri}" }, "CodeActionPath": ["Suppress or configure issues", "Configure CS0168 severity", "None"] } },
		          { "title": "Error", "kind": "quickfix",
		            "data": { "UniqueIdentifier": "Error", "CustomTags": [],
		              "Range": { "start": { "line": 4, "character": 12 }, "end": { "line": 4, "character": 18 } },
		              "TextDocument": { "uri": "{uri}" }, "CodeActionPath": ["Suppress or configure issues", "Configure CS0168 severity", "Error"] } }
		        ] } ] },
		    "data": { "UniqueIdentifier": "Suppress or configure issues", "CustomTags": [], "CodeActionPath": ["Suppress or configure issues"], "NestedCodeActions": [] }
		  }
		]
		""";
}
