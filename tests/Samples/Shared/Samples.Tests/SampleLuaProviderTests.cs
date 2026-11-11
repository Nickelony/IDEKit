using System.IO;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.LanguageFeatures.Rename;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

#if AVALONIAEDIT
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Covers the in-process Lua providers of the sample on their own: the unknown-function diagnostics, the hover text and the rename.
/// </summary>
[TestClass]
public sealed class SampleLuaProviderTests
{
	[TestMethod]
	public async Task Diagnostics_ReportACallOfAnUnknownFunctionAsAnError_ButNotACallInAComment()
	{
		IReadOnlyList<Diagnostic> diagnostics = await new LuaDiagnosticsProvider().GetDiagnosticsAsync(
			new DiagnosticsRequest(TestDocumentUris.Of("test.lua"), "local function greet(name) end\ngreet(1)\nprnt(2) -- not(3)\nprint(\"call(4)\")")
		);

		Diagnostic unknown = diagnostics.Single(diagnostic => diagnostic.Code == "unknown-function");

		Assert.AreEqual(DiagnosticSeverity.Error, unknown.Severity);
		Assert.AreEqual("Unknown function 'prnt'", unknown.Message);
	}

	[TestMethod]
	public async Task Diagnostics_DoNotReportRequire_OrAFieldOfADeclaredTable()
	{
		IReadOnlyList<Diagnostic> diagnostics = await new LuaDiagnosticsProvider().GetDiagnosticsAsync(
			new DiagnosticsRequest(TestDocumentUris.Of("test.lua"), "local util = require(\"lib.util\")\nprint(util.shout(\"done\"))\nprint(other.shout(1))")
		);

		Assert.AreEqual("Unknown function 'other.shout'", diagnostics.Single(diagnostic => diagnostic.Code == "unknown-function").Message);
	}

	[TestMethod]
	public async Task Hover_OfADeclaredFunction_ShowsItsHeaderAndItsDocumentationComment()
	{
		const string script = "--- Greets a name.\n---@param name string The name.\nlocal function greet(name)\nend\ngreet(1)";

		HoverInformation? hover = await new KeywordHoverProvider().GetHoverAsync(
			new HoverRequest(TestDocumentUris.Of("test.lua"), script, script.LastIndexOf("greet", StringComparison.Ordinal) + 1)
		);

		Assert.IsNotNull(hover);
		Assert.AreEqual("```lua\nlocal function greet(name)\n```\n\nGreets a name.\n\n_@param_ `name` string The name.", hover.Content.Value);
	}

	[TestMethod]
	public async Task Hover_OfAParameter_NamesTheFunctionItBelongsTo()
	{
		const string script = "local function greet(name)\n    return name\nend";

		HoverInformation? hover = await new KeywordHoverProvider().GetHoverAsync(
			new HoverRequest(TestDocumentUris.Of("test.lua"), script, script.LastIndexOf("name", StringComparison.Ordinal) + 1)
		);

		Assert.IsNotNull(hover);
		Assert.AreEqual("```lua\n(parameter) name\n```\n\nA parameter of `greet`.", hover.Content.Value);
	}

	[TestMethod]
	public async Task Rename_OfTheMemberOfADottedName_KeepsTheQualifier_AndFollowsTheCallInAnotherOpenDocument()
	{
		const string module = "local util = {}\nfunction util.shout(text)\nend";
		const string caller = "local util = require(\"lib.util\")\nprint(util.shout(\"done\"), util.shouts, other.shout)";

		var provider = new IdentifierRenameProvider(() => [(TempFile("lib.lua"), module), (TempFile("main.lua"), caller)]);

		WorkspaceEdit? edit = await provider.GetRenameEditsAsync(
			new RenameRequest(
				documentUri: TestDocumentUris.Of(TempFile("lib.lua")),
				documentText: module,
				symbolOffset: module.IndexOf("shout", StringComparison.Ordinal) + 2,
				newName: "yell"
			)
		);

		Assert.IsNotNull(edit);

		Assert.AreSequenceEqual(
			[TestDocumentUris.Of(TempFile("lib.lua")).ToString(), TestDocumentUris.Of(TempFile("main.lua")).ToString()],
			edit.DocumentEdits.Select(documentEdit => documentEdit.DocumentUri.ToString())
		);

		Assert.AreEqual("local util = {}\nfunction util.yell(text)\nend", ApplyTo(module, edit.DocumentEdits[0]));

		Assert.AreEqual(
			"local util = require(\"lib.util\")\nprint(util.yell(\"done\"), util.shouts, other.shout)",
			ApplyTo(caller, edit.DocumentEdits[1])
		);
	}

	[TestMethod]
	public async Task PrepareRename_OnTheMemberOfADottedName_SelectsTheMemberAlone()
	{
		const string module = "local util = {}\nfunction util.shout(text)\nend";
		var provider = new IdentifierRenameProvider(() => []);

		int offset = module.IndexOf("shout", StringComparison.Ordinal) + 2;

		RenamePreparation? preparation = await provider.PrepareRenameAsync(
			new RenamePreparationRequest(TestDocumentUris.Of(TempFile("lib.lua")), module, offset)
		);

		Assert.IsNotNull(preparation);
		Assert.AreEqual("shout", preparation.Placeholder);
		Assert.AreEqual(new TextPositionRange(new TextPosition(1, 14), new TextPosition(1, 19)), preparation.Range);
	}

	[TestMethod]
	public async Task PrepareRename_OffAnyName_NamesNoSymbol()
	{
		var provider = new IdentifierRenameProvider(() => []);

		RenamePreparation? preparation = await provider.PrepareRenameAsync(
			new RenamePreparationRequest(TestDocumentUris.Of(TempFile("lib.lua")), "  ", 1)
		);

		Assert.IsNull(preparation);
	}

	[TestMethod]
	public async Task Rename_OfTheQualifierOfADottedName_KeepsTheMember()
	{
		const string module = "local util = {}\nfunction util.shout(text)\nend\nreturn util";
		var provider = new IdentifierRenameProvider(() => []);

		WorkspaceEdit? edit = await provider.GetRenameEditsAsync(
			new RenameRequest(
				documentUri: TestDocumentUris.Of(TempFile("lib.lua")),
				documentText: module,
				symbolOffset: module.IndexOf("util.shout", StringComparison.Ordinal) + 2,
				newName: "helpers"
			)
		);

		Assert.IsNotNull(edit);
		Assert.AreEqual("local helpers = {}\nfunction helpers.shout(text)\nend\nreturn helpers", ApplyTo(module, edit.DocumentEdits.Single()));
	}

	[TestMethod]
	public async Task Rename_WhereTheCaretIsOnNoName_AnswersNothing()
	{
		const string module = "function util.shout(text)\nend\n\n";
		var provider = new IdentifierRenameProvider(() => [(TempFile("main.lua"), "print(util.shout(1))")]);

		WorkspaceEdit? edit = await provider.GetRenameEditsAsync(
			new RenameRequest(documentUri: TestDocumentUris.Of(TempFile("lib.lua")), documentText: module, symbolOffset: module.Length, newName: "yell")
		);

		Assert.IsNull(edit);
	}

	[TestMethod]
	public async Task Rename_LeavesOutAnOpenDocumentThatDoesNotUseTheSymbol()
	{
		const string module = "function util.shout(text)\nend";
		var provider = new IdentifierRenameProvider(() => [(TempFile("main.lua"), "print(other.shout(1))")]);

		WorkspaceEdit? edit = await provider.GetRenameEditsAsync(
			new RenameRequest(
				documentUri: TestDocumentUris.Of(TempFile("lib.lua")),
				documentText: module,
				symbolOffset: module.IndexOf("shout", StringComparison.Ordinal),
				newName: "yell"
			)
		);

		Assert.IsNotNull(edit);
		Assert.AreSequenceEqual([TestDocumentUris.Of(TempFile("lib.lua")).ToString()], edit.DocumentEdits.Select(documentEdit => documentEdit.DocumentUri.ToString()));
	}

	private static string TempFile(string name) => Path.Combine(Path.GetTempPath(), name);

	private static string ApplyTo(string text, TextDocumentEdit documentEdit)
	{
		var lineMap = TextLineMap.Build(text);

		// The edits apply from the end of the text, so an earlier range keeps its offsets.
		foreach (TextEdit textEdit in documentEdit.TextEdits.OrderByDescending(textEdit => textEdit.Range.Start))
		{
			Assert.IsTrue(lineMap.TryGetOffsets(textEdit.Range, out TextRange range));
			text = text.Remove(range.Offset, range.Length).Insert(range.Offset, textEdit.NewText);
		}

		return text;
	}
}
