using System.Text.Json;
using Nickelony.CodeKit.Text;

namespace Nickelony.Lsp.Roslyn.Tests;

/// <summary>
/// Covers the edit that the client commits for a completion whose command the Roslyn language server leaves to it.
/// </summary>
[TestClass]
public sealed class ClientCompletionEditBuilderTests
{
	private const string DocumentUri = "file:///C:/Work/Probe.cs";
	private const string ComplexEditCommandName = "roslyn.client.completionComplexEdit";

	[TestMethod]
	public void Build_OverrideCompletion_ReadsTheEditAndTheCaretOfTheServer()
	{
		ClientCompletionEdit? edit = Build(RoslynCompletionTestHelpers.OverrideResolved(DocumentUri));

		Assert.IsNotNull(edit);
		Assert.AreEqual(new TextPositionRange(new TextPosition(8, 4), new TextPosition(8, 13)), edit.Range);
		Assert.AreEqual("public override global::System.String Describe()\r\n    {\r\n        return base.Describe();\r\n    }", edit.NewText);
		Assert.IsFalse(edit.IsSnippet);
		Assert.AreEqual(RoslynCompletionTestHelpers.OverrideResultCaret, edit.ResultingCaretOffset);
	}

	[TestMethod]
	public void Build_AwaitCompletion_ReadsTheEditThatStartsBeforeTheWordAndNamesNoCaret()
	{
		ClientCompletionEdit? edit = Build(RoslynCompletionTestHelpers.AwaitResolved(DocumentUri));

		Assert.IsNotNull(edit);

		// The range starts in the line of the method, above the word, because the method needs its async modifier.
		Assert.AreEqual(new TextPositionRange(new TextPosition(4, 4), new TextPosition(6, 20)), edit.Range);
		Assert.AreEqual("async Task M()\r\n    {\r\n        var x = await", edit.NewText);
		Assert.IsNull(edit.ResultingCaretOffset);
	}

	[TestMethod]
	public void Build_SnippetText_IsMarkedAsASnippet()
	{
		ClientCompletionEdit? edit = Build(
			ComplexEditCommandName,
			"""{ "uri": "u" }""",
			"""{ "range": { "start": { "line": 0, "character": 0 }, "end": { "line": 0, "character": 1 } }, "newText": "x$0" }""",
			"true",
			"2"
		);

		Assert.IsNotNull(edit);
		Assert.IsTrue(edit.IsSnippet);
	}

	[TestMethod]
	public void Build_CommandsOfOtherNames_ReturnNull()
	{
		Assert.IsNull(
			Build(
				"roslyn.client.nestedCodeAction",
				"""{ "uri": "u" }""",
				"""{ "range": { "start": { "line": 0, "character": 0 }, "end": { "line": 0, "character": 1 } }, "newText": "x" }""",
				"false",
				"-1"
			)
		);
	}

	[TestMethod]
	public void Build_WithoutTheEdit_ReturnsNull()
	{
		Assert.IsNull(Build(ComplexEditCommandName));
		Assert.IsNull(Build(ComplexEditCommandName, """{ "uri": "u" }"""));
	}

	[TestMethod]
	public void Build_EditWithoutARange_ReturnsNull() =>
		Assert.IsNull(Build(ComplexEditCommandName, """{ "uri": "u" }""", """{ "newText": "x" }""", "false", "-1"));

	[TestMethod]
	public void Build_EditWithoutText_ReturnsNull()
	{
		Assert.IsNull(
			Build(
				ComplexEditCommandName,
				"""{ "uri": "u" }""",
				"""{ "range": { "start": { "line": 0, "character": 0 }, "end": { "line": 0, "character": 1 } } }""",
				"false",
				"-1"
			)
		);
	}

	[TestMethod]
	public void Build_EditOfAnotherShape_ReturnsNull() =>
		Assert.IsNull(Build(ComplexEditCommandName, """{ "uri": "u" }""", """[ "not", "an", "edit" ]""", "false", "-1"));

	[TestMethod]
	public void Build_CaretThatIsNotANumber_LeavesTheCaretAfterTheText()
	{
		ClientCompletionEdit? edit = Build(
			ComplexEditCommandName,
			"""{ "uri": "u" }""",
			"""{ "range": { "start": { "line": 0, "character": 0 }, "end": { "line": 0, "character": 1 } }, "newText": "x" }""",
			"false",
			"\"soon\""
		);

		Assert.IsNotNull(edit);
		Assert.IsNull(edit.ResultingCaretOffset);
	}

	private static ClientCompletionEdit? Build(JsonElement resolved)
	{
		return ClientCompletionEditBuilder.Build(
			new ClientCompletionCommand(
				resolved.GetProperty("command").GetProperty("command").GetString() ?? string.Empty,
				RoslynCompletionTestHelpers.ArgumentsOf(resolved)
			)
		);
	}

	private static ClientCompletionEdit? Build(string name, params string[] arguments)
	{
		return ClientCompletionEditBuilder.Build(
			new ClientCompletionCommand(name, [.. arguments.Select(static argument => JsonDocument.Parse(argument).RootElement.Clone())])
		);
	}
}
