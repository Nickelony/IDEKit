using System.IO;
using Nickelony.CodeKit.LanguageFeatures.CodeLenses;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.DocumentColors;
using Nickelony.CodeKit.LanguageFeatures.DocumentLinks;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.LanguageFeatures.Hierarchy;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.LanguageFeatures.InlayHints;
using Nickelony.CodeKit.LanguageFeatures.InlineCompletions;
using Nickelony.CodeKit.LanguageFeatures.InlineValues;
using Nickelony.CodeKit.LanguageFeatures.LinkedEditing;
using Nickelony.CodeKit.LanguageFeatures.Rename;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Testing;
using Nickelony.Toolkit.ColorSpaces;
using Nickelony.Toolkit.LocalPaths;

#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Covers the in-process Lua providers of the sample on their own: the unknown-function diagnostics, the hover text
/// and the rename.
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
	public async Task Diagnostics_ReportASecondDeclarationAsAWarning_ThatPointsBackToTheFirstOne()
	{
		const string script = "function greet(name) end\nlocal x = 1\nfunction greet(other) end";

		IReadOnlyList<Diagnostic> diagnostics = await new LuaDiagnosticsProvider().GetDiagnosticsAsync(
			new DiagnosticsRequest(TestDocumentUris.Of("test.lua"), script)
		);

		Diagnostic repeated = diagnostics.Single(diagnostic => diagnostic.Code == "repeated-declaration");

		Assert.AreEqual(DiagnosticSeverity.Warning, repeated.Severity);
		Assert.AreEqual("Function 'greet' is declared again", repeated.Message);
		Assert.AreEqual(script.LastIndexOf("greet", StringComparison.Ordinal), repeated.Range.Offset);

		DiagnosticRelatedInformation first = Assert.ContainsSingle(repeated.RelatedInformation);

		Assert.AreEqual(TestDocumentUris.Of("test.lua"), first.DocumentUri);
		Assert.AreEqual(new TextPositionRange(new TextPosition(0, 9), new TextPosition(0, 14)), first.Range);
		Assert.AreEqual("First declared here", first.Message);
	}

	[TestMethod]
	public async Task Diagnostics_DoNotReportAFunctionThatIsDeclaredOnce()
	{
		IReadOnlyList<Diagnostic> diagnostics = await new LuaDiagnosticsProvider().GetDiagnosticsAsync(
			new DiagnosticsRequest(TestDocumentUris.Of("test.lua"), "function greet(name) end\nfunction shout(name) end")
		);

		Assert.IsFalse(diagnostics.Any(diagnostic => diagnostic.Code == "repeated-declaration"));
	}

	[TestMethod]
	public async Task Diagnostics_DoNotReportRequire_OrAFieldOfADeclaredTable()
	{
		IReadOnlyList<Diagnostic> diagnostics = await new LuaDiagnosticsProvider().GetDiagnosticsAsync(
			new DiagnosticsRequest(
				TestDocumentUris.Of("test.lua"),
				"local util = require(\"lib.util\")\nprint(util.shout(\"done\"))\nprint(other.shout(1))"
			)
		);

		Assert.AreEqual("Unknown function 'other.shout'", diagnostics.Single(diagnostic => diagnostic.Code == "unknown-function").Message);
	}

	[TestMethod]
	public async Task RequireLinks_NameTheFileOfEachRequiredModuleThatExists_AndSkipAModuleThatDoesNot()
	{
		using var directory = new TemporaryFolder("sample-links-");

		Directory.CreateDirectory(Path.Combine(directory.Path, "lib", "pack"));

		string util = Path.Combine(directory.Path, "lib", "util.lua");
		string pack = Path.Combine(path1: directory.Path, path2: "lib", path3: "pack", path4: "init.lua");

		await File.WriteAllTextAsync(util, "return {}", TestContext.CancellationToken);
		await File.WriteAllTextAsync(pack, "return {}", TestContext.CancellationToken);

		const string script = "local a = require(\"lib.util\")\nlocal b = require 'lib.pack'\nlocal c = require(\"lib.missing\")";

		IReadOnlyList<DocumentLink>? links = await new RequireLinkProvider().GetDocumentLinksAsync(
			new DocumentLinkRequest(TestDocumentUris.Of(Path.Combine(directory.Path, "main.lua")), script),
			TestContext.CancellationToken
		);

		Assert.IsNotNull(links);
		Assert.AreSequenceEqual(["lib.util", "lib.pack"], links.Select(link => script.Substring(link.Range.Offset, link.Range.Length)));

		Assert.AreEqual(DocumentUri.FromLocalPath(util).ToString(), links[0].Target!.ToString());
		Assert.AreEqual(DocumentUri.FromLocalPath(pack).ToString(), links[1].Target!.ToString());
		Assert.AreEqual("Open util.lua", links[0].Tooltip);
	}

	[TestMethod]
	public async Task RequireLinks_FindAModuleInAFolderAboveTheDocument_AndLinkNothingInADocumentWithoutAFile()
	{
		using var directory = new TemporaryFolder("sample-links-");

		Directory.CreateDirectory(Path.Combine(directory.Path, "lib"));
		Directory.CreateDirectory(Path.Combine(directory.Path, "src"));

		string util = Path.Combine(directory.Path, "lib", "util.lua");

		await File.WriteAllTextAsync(util, "return {}", TestContext.CancellationToken);

		const string script = "require(\"lib.util\")";

		IReadOnlyList<DocumentLink>? nested = await new RequireLinkProvider().GetDocumentLinksAsync(
			new DocumentLinkRequest(TestDocumentUris.Of(Path.Combine(directory.Path, "src", "main.lua")), script),
			TestContext.CancellationToken
		);

		IReadOnlyList<DocumentLink>? untitled = await new RequireLinkProvider().GetDocumentLinksAsync(
			new DocumentLinkRequest(DocumentUri.Untitled("Untitled-1"), script),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentUri.FromLocalPath(util).ToString(), Assert.ContainsSingle(nested!).Target!.ToString());
		Assert.IsEmpty(untitled!);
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

		WorkspaceEdit? edit = (await provider.GetRenameEditsAsync(
			new RenameRequest(
				documentUri: TestDocumentUris.Of(TempFile("lib.lua")),
				documentText: module,
				symbolOffset: module.IndexOf("shout", StringComparison.Ordinal) + 2,
				newName: "yell"
			)
		)).Edit;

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

		RenamePreparationResult result = await provider.PrepareRenameAsync(
			new RenamePreparationRequest(TestDocumentUris.Of(TempFile("lib.lua")), module, offset)
		);

		Assert.AreEqual(RenamePreparationOutcome.Renameable, result.Outcome);
		Assert.AreEqual("shout", result.Preparation?.Placeholder);
		Assert.AreEqual(new TextPositionRange(new TextPosition(1, 14), new TextPosition(1, 19)), result.Preparation?.Range);
	}

	[TestMethod]
	public async Task PrepareRename_OffAnyName_IsNotRenameable()
	{
		var provider = new IdentifierRenameProvider(() => []);

		RenamePreparationResult result = await provider.PrepareRenameAsync(
			new RenamePreparationRequest(TestDocumentUris.Of(TempFile("lib.lua")), "  ", 1)
		);

		Assert.AreEqual(RenamePreparationResult.NotRenameable(), result);
	}

	[TestMethod]
	public async Task Rename_OfTheQualifierOfADottedName_KeepsTheMember()
	{
		const string module = "local util = {}\nfunction util.shout(text)\nend\nreturn util";
		var provider = new IdentifierRenameProvider(() => []);

		WorkspaceEdit? edit = (await provider.GetRenameEditsAsync(
			new RenameRequest(
				documentUri: TestDocumentUris.Of(TempFile("lib.lua")),
				documentText: module,
				symbolOffset: module.IndexOf("util.shout", StringComparison.Ordinal) + 2,
				newName: "helpers"
			)
		)).Edit;

		Assert.IsNotNull(edit);
		Assert.AreEqual("local helpers = {}\nfunction helpers.shout(text)\nend\nreturn helpers", ApplyTo(module, edit.DocumentEdits.Single()));
	}

	[TestMethod]
	public async Task Rename_WhereTheCaretIsOnNoName_AnswersNothing()
	{
		const string module = "function util.shout(text)\nend\n\n";
		var provider = new IdentifierRenameProvider(() => [(TempFile("main.lua"), "print(util.shout(1))")]);

		RenameResult result = await provider.GetRenameEditsAsync(
			new RenameRequest(
				documentUri: TestDocumentUris.Of(TempFile("lib.lua")),
				documentText: module,
				symbolOffset: module.Length,
				newName: "yell"
			)
		);

		Assert.AreEqual(RenameResult.NothingToChange(), result);
	}

	[TestMethod]
	public void ARefusedRename_ShowsTheExplanationOfTheServer_AndAGenericOneWithoutIt()
	{
		Assert.AreEqual("Not a valid name.", SampleNavigation.DescribeRefusal(RenameResult.Rejected("Not a valid name.")));
		Assert.AreEqual("The language server refused the rename.", SampleNavigation.DescribeRefusal(RenameResult.Rejected()));
		Assert.AreEqual("The language server did not answer the rename.", SampleNavigation.DescribeRefusal(RenameResult.Failed()));

		Assert.AreEqual(
			"The rename changes files, which this sample does not apply.",
			SampleNavigation.DescribeRefusal(RenameResult.FileOperationsWithheld())
		);

		Assert.AreEqual("There is no symbol to rename at the caret.", SampleNavigation.DescribeRefusal(RenameResult.NothingToChange()));
	}

	[TestMethod]
	public async Task Rename_LeavesOutAnOpenDocumentThatDoesNotUseTheSymbol()
	{
		const string module = "function util.shout(text)\nend";
		var provider = new IdentifierRenameProvider(() => [(TempFile("main.lua"), "print(other.shout(1))")]);

		WorkspaceEdit? edit = (await provider.GetRenameEditsAsync(
			new RenameRequest(
				documentUri: TestDocumentUris.Of(TempFile("lib.lua")),
				documentText: module,
				symbolOffset: module.IndexOf("shout", StringComparison.Ordinal),
				newName: "yell"
			)
		)).Edit;

		Assert.IsNotNull(edit);

		Assert.AreSequenceEqual(
			[TestDocumentUris.Of(TempFile("lib.lua")).ToString()],
			edit.DocumentEdits.Select(documentEdit => documentEdit.DocumentUri.ToString())
		);
	}

	[TestMethod]
	public async Task ParameterNameHints_StandBeforeEachArgumentOfACallToADeclaredFunction()
	{
		const string script = "local function move(x, y, speed) end\nmove(10, 2 * (3 + 4), speed)\nmove(1)\nprint(move)";

		IReadOnlyList<InlayHint>? hints = await new ParameterNameHintProvider().GetInlayHintsAsync(
			new InlayHintRequest(TestDocumentUris.Of("move.lua"), script, new TextRange(0, script.Length)),
			TestContext.CancellationToken
		);

		Assert.IsNotNull(hints);

		// The argument that already says its parameter name needs no hint, and the declaration is not a call.
		Assert.AreSequenceEqual(["x:", "y:", "x:"], hints.Select(hint => hint.Label));
		Assert.AreSequenceEqual(["1", "2", "1"], hints.Select(hint => script.Substring(hint.Offset, 1)));
		Assert.IsTrue(hints.All(hint => hint.Kind == InlayHintKind.Parameter && hint.PaddingRight));
	}

	[TestMethod]
	public async Task ParameterNameHints_SkipACallInACommentOrAStringAndAnArgumentBeyondTheParameters()
	{
		const string script = "local function one(a) end\n-- one(1)\nprint(\"one(2)\")\none(3, 4)";

		IReadOnlyList<InlayHint>? hints = await new ParameterNameHintProvider().GetInlayHintsAsync(
			new InlayHintRequest(TestDocumentUris.Of("one.lua"), script, new TextRange(0, script.Length)),
			TestContext.CancellationToken
		);

		InlayHint hint = Assert.ContainsSingle(hints!);

		Assert.AreEqual("a:", hint.Label);
		Assert.AreEqual(script.LastIndexOf('3'), hint.Offset);
	}

	[TestMethod]
	public async Task ParameterNameHints_ListOnlyTheHintsInsideTheRequestedRange()
	{
		const string script = "local function f(a) end\nf(1)\nf(2)";
		int secondLine = script.LastIndexOf('f');

		IReadOnlyList<InlayHint>? hints = await new ParameterNameHintProvider().GetInlayHintsAsync(
			new InlayHintRequest(TestDocumentUris.Of("f.lua"), script, TextRange.FromBounds(secondLine, script.Length)),
			TestContext.CancellationToken
		);

		Assert.AreEqual(script.LastIndexOf('2'), Assert.ContainsSingle(hints!).Offset);
	}

	[TestMethod]
	public async Task FunctionReferenceLenses_CountTheUsesOfEachDeclaredFunction_AboveItsName_IgnoringCommentsAndStrings()
	{
		const string script = "local function a() end\nlocal function b() end\na()\na()\n-- b()\nprint(\"b()\")";

		IReadOnlyList<CodeLens>? lenses = await new FunctionReferenceLensProvider().GetCodeLensesAsync(
			new CodeLensRequest(TestDocumentUris.Of("lens.lua"), script),
			TestContext.CancellationToken
		);

		Assert.IsNotNull(lenses);
		Assert.AreSequenceEqual(["2 references", "0 references"], lenses.Select(lens => lens.Title));
		Assert.AreEqual(new TextRange(script.IndexOf("a()", StringComparison.Ordinal), 0), lenses[0].Range);
		Assert.AreEqual(FunctionReferenceLensProvider.FindReferencesCommand, lenses[0].Command!.Name);
		Assert.AreEqual(lenses[0].Range.Offset, lenses[0].Command!.Arguments[0]);
	}

	[TestMethod]
	public async Task FunctionReferenceLenses_AFunctionUsedOnce_ReadsInTheSingular()
	{
		const string script = "local function a() end\na()";

		IReadOnlyList<CodeLens>? lenses = await new FunctionReferenceLensProvider().GetCodeLensesAsync(
			new CodeLensRequest(TestDocumentUris.Of("lens.lua"), script),
			TestContext.CancellationToken
		);

		Assert.AreEqual("1 reference", Assert.ContainsSingle(lenses!).Title);
	}

	private const string CallScript =
		"local function leaf() end\nlocal function mid()\n  leaf()\n  leaf()\nend\nlocal function top()\n  mid() -- leaf()\n  print(\"leaf()\")\nend\ntop()";

	private static async Task<HierarchyItem> PreparedAsync(
		FunctionCallHierarchyProvider provider,
		string at,
		CancellationToken cancellationToken,
		string text = CallScript
	)
	{
		IReadOnlyList<HierarchyItem> items = await provider.PrepareCallHierarchyAsync(
			new HierarchyRequest(TestDocumentUris.Of("calls.lua"), text, text.IndexOf(at, StringComparison.Ordinal)),
			cancellationToken
		);

		return Assert.ContainsSingle(items);
	}

	[TestMethod]
	public async Task CallHierarchy_PreparesTheFunctionAtANameOrInsideItsBody_ButNotTheMainChunk()
	{
		var provider = new FunctionCallHierarchyProvider();

		HierarchyItem declared = await PreparedAsync(provider, "leaf", TestContext.CancellationToken);
		HierarchyItem called = await PreparedAsync(provider, "mid() --", TestContext.CancellationToken);
		HierarchyItem inside = await PreparedAsync(provider, "print", TestContext.CancellationToken);

		Assert.AreEqual("leaf", declared.Name);
		Assert.AreEqual("leaf()", declared.Detail);
		Assert.AreEqual(new TextPosition(0, 15), declared.SelectionRange.Start);
		Assert.AreEqual("mid", called.Name);
		Assert.AreEqual("top", inside.Name);

		IReadOnlyList<HierarchyItem> outside = await provider.PrepareCallHierarchyAsync(
			new HierarchyRequest(TestDocumentUris.Of("calls.lua"), CallScript, CallScript.Length),
			TestContext.CancellationToken
		);

		Assert.IsEmpty(outside, "The end of the text lies in the top-level code, which no hierarchy is prepared for.");
	}

	[TestMethod]
	public async Task CallHierarchy_IncomingCallsGroupTheCallSitesByCaller_AndIgnoreCommentsAndStrings()
	{
		var provider = new FunctionCallHierarchyProvider();
		HierarchyItem leaf = await PreparedAsync(provider, "leaf", TestContext.CancellationToken);

		IReadOnlyList<HierarchyCall> callers = (await provider.GetIncomingCallsAsync(leaf, TestContext.CancellationToken))!;

		HierarchyCall mid = Assert.ContainsSingle(callers);

		Assert.AreEqual("mid", mid.Item.Name);
		Assert.AreSequenceEqual([2, 3], [.. mid.CallRanges.Select(range => range.Start.Line)]);

		// The one level below: who calls mid is top, and the main chunk calls top.
		IReadOnlyList<HierarchyCall> callersOfMid = (await provider.GetIncomingCallsAsync(mid.Item, TestContext.CancellationToken))!;
		HierarchyCall top = Assert.ContainsSingle(callersOfMid);

		IReadOnlyList<HierarchyCall> callersOfTop = (await provider.GetIncomingCallsAsync(top.Item, TestContext.CancellationToken))!;
		HierarchyCall chunk = Assert.ContainsSingle(callersOfTop);

		Assert.AreEqual(FunctionCallGraph.ChunkName, chunk.Item.Name);
		Assert.AreEqual(9, Assert.ContainsSingle(chunk.CallRanges).Start.Line);
		Assert.IsEmpty((await provider.GetIncomingCallsAsync(chunk.Item, TestContext.CancellationToken))!);
	}

	[TestMethod]
	public async Task CallHierarchy_OutgoingCallsListTheDeclaredFunctionsABodyCalls_AndARecursiveFunctionCallsItself()
	{
		var provider = new FunctionCallHierarchyProvider();
		HierarchyItem top = await PreparedAsync(provider, "top", TestContext.CancellationToken);

		HierarchyCall mid = Assert.ContainsSingle((await provider.GetOutgoingCallsAsync(top, TestContext.CancellationToken))!);

		Assert.AreEqual("mid", mid.Item.Name);
		Assert.AreEqual(6, Assert.ContainsSingle(mid.CallRanges).Start.Line);

		const string recursive = "local function loop(n)\n  if n > 0 then\n    loop(n - 1)\n  end\nend";
		HierarchyItem loop = await PreparedAsync(provider, at: "loop", cancellationToken: TestContext.CancellationToken, text: recursive);

		Assert.AreEqual("loop", Assert.ContainsSingle((await provider.GetOutgoingCallsAsync(loop, TestContext.CancellationToken))!).Item.Name);
		Assert.AreEqual("loop", Assert.ContainsSingle((await provider.GetIncomingCallsAsync(loop, TestContext.CancellationToken))!).Item.Name);
	}

	[TestMethod]
	public async Task CallHierarchy_AnItemOfAnotherProvider_GetsNoAnswer()
	{
		var provider = new FunctionCallHierarchyProvider();

		var foreign = new HierarchyItem(
			name: "x",
			kind: Nickelony.CodeKit.LanguageFeatures.DocumentSymbols.DocumentSymbolKind.Function,
			documentUri: TestDocumentUris.Of("calls.lua"),
			range: default,
			selectionRange: default
		);

		Assert.IsNull(await provider.GetIncomingCallsAsync(foreign, TestContext.CancellationToken));
		Assert.IsNull(await provider.GetOutgoingCallsAsync(foreign, TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task TemplateInlineCompletions_OfferTheTemplatesThatStartWithTheWordBeforeTheCaret()
	{
		const string script = "local x = 1\nf";

		IReadOnlyList<InlineCompletionItem>? items = await new TemplateInlineCompletionProvider().GetInlineCompletionsAsync(
			new InlineCompletionRequest(TestDocumentUris.Of("t.lua"), script, script.Length),
			TestContext.CancellationToken
		);

		Assert.IsNotNull(items);

		Assert.AreSequenceEqual(
			["for i = 1, 10 do end", "for key, value in pairs(table) do end", "function name(parameters) end"],
			items.Select(item => item.InsertText)
		);

		Assert.IsTrue(items.All(item => item.Range == TextRange.FromBounds(script.Length - 1, script.Length)));
	}

	[TestMethod]
	public async Task TemplateInlineCompletions_OfferNothingInFrontOfCode_AndNothingAfterAPauseInMidAir_ButEveryTemplateWhenInvoked()
	{
		var provider = new TemplateInlineCompletionProvider();
		DocumentUri uri = TestDocumentUris.Of("t.lua");

		Assert.IsEmpty((await provider.GetInlineCompletionsAsync(new InlineCompletionRequest(uri, "f x", 1), TestContext.CancellationToken))!);
		Assert.IsEmpty((await provider.GetInlineCompletionsAsync(new InlineCompletionRequest(uri, "x = ", 4), TestContext.CancellationToken))!);

		IReadOnlyList<InlineCompletionItem> all = (
			await provider.GetInlineCompletionsAsync(
				new InlineCompletionRequest(documentUri: uri, documentText: "x = ", caretOffset: 4, triggerKind: InlineCompletionTriggerKind.Invoked),
				TestContext.CancellationToken
			)
		)!;

		Assert.IsGreaterThan(5, all.Count);
	}

	[TestMethod]
	public async Task HexColors_AreTheQuotedHexadecimalStrings_WithTheirChannels()
	{
		const string script =
			"local a = \"#ff8000\"\nlocal b = '#0f0'\nlocal c = \"#00000080\"\nlocal d = \"#ff800\"\nlocal e = \"#ff8000'\nlocal f = #ff8000";

		IReadOnlyList<DocumentColor>? colors = await new HexColorProvider().GetDocumentColorsAsync(
			new DocumentColorRequest(TestDocumentUris.Of("colors.lua"), script),
			TestContext.CancellationToken
		);

		Assert.IsNotNull(colors);
		Assert.HasCount(3, colors);

		Assert.AreEqual(new TextRange(script.IndexOf("#ff8000", StringComparison.Ordinal), 7), colors[0].Range);
		Assert.AreEqual(RgbColor.FromArgb(ArgbColor.FromRgb(255, 128, 0)), colors[0].Color);

		Assert.AreEqual("#0f0", colors[1].Range.GetText(script));
		Assert.AreEqual(RgbColor.FromArgb(ArgbColor.FromRgb(0, 255, 0)), colors[1].Color);

		Assert.AreEqual("#00000080", colors[2].Range.GetText(script));
		Assert.AreEqual(RgbColor.FromArgb(new ArgbColor(A: 128, R: 0, G: 0, B: 0)), colors[2].Color);
	}

	[TestMethod]
	public async Task HexColors_Presentations_WriteTheHexadecimalFormAndAnRgbCall_WithTheAlphaOnlyWhenTheColorIsNotOpaque()
	{
		const string script = "local a = \"#ff8000\"";

		var documentUri = TestDocumentUris.Of("colors.lua");
		var range = new TextRange(11, 7);

		IReadOnlyList<ColorPresentation> opaque = await new HexColorProvider().GetColorPresentationsAsync(
			new ColorPresentationRequest(documentUri, documentText: script, range, color: RgbColor.FromArgb(ArgbColor.FromRgb(255, 128, 0))),
			TestContext.CancellationToken
		);

		Assert.AreSequenceEqual(["#ff8000", "rgb(255, 128, 0)"], opaque.Select(presentation => presentation.Label));
		Assert.AreEqual(new TextIncrementalEdit(range, "rgb(255, 128, 0)"), opaque[1].TextEdit);

		IReadOnlyList<ColorPresentation> translucent = await new HexColorProvider().GetColorPresentationsAsync(
			new ColorPresentationRequest(
				documentUri,
				documentText: script,
				range,
				color: RgbColor.FromArgb(new ArgbColor(A: 204, R: 255, G: 128, B: 0))
			),

			TestContext.CancellationToken
		);

		Assert.AreSequenceEqual(["#ff8000cc", "rgba(255, 128, 0, 0.80)"], translucent.Select(presentation => presentation.Label));
	}

	[TestMethod]
	public async Task LinkedNames_AreTheWholeNameOccurrencesOutsideCommentsAndStrings()
	{
		const string script = "local total = 0\n-- total here\nprint(\"total\")\ntotal = total + 1\nlocal totals = total";

		IReadOnlyList<TextRange> ranges = await LinkedAsync(script, script.IndexOf("total", StringComparison.Ordinal) + 2);

		Assert.AreSequenceEqual(
			[
				script.IndexOf("total", StringComparison.Ordinal),
				script.IndexOf("total = total", StringComparison.Ordinal),
				script.IndexOf("total + 1", StringComparison.Ordinal),
				script.LastIndexOf("total", StringComparison.Ordinal),
			],

			ranges.Select(range => range.Offset)
		);

		Assert.IsTrue(ranges.All(range => range.GetText(script) == "total"));
	}

	[TestMethod]
	public async Task LinkedNames_AMemberLinksOnlyWithTheMembersOfThatName()
	{
		const string script = "local text = 1\nutil.text(text)\nother.text()";

		IReadOnlyList<TextRange> member = await LinkedAsync(script, script.IndexOf(".text", StringComparison.Ordinal) + 3);

		Assert.AreSequenceEqual(
			[script.IndexOf(".text", StringComparison.Ordinal) + 1, script.LastIndexOf(".text", StringComparison.Ordinal) + 1],
			member.Select(range => range.Offset)
		);

		IReadOnlyList<TextRange> local = await LinkedAsync(script, script.IndexOf("text", StringComparison.Ordinal) + 1);

		Assert.HasCount(2, local, "The local name and its use as an argument link, and the members do not.");
	}

	[TestMethod]
	public async Task LinkedNames_LinkNothingForAKeywordAStrayCaretOrANameThatStandsAlone()
	{
		const string script = "local alone = 1\nif alone then end\n-- comment";

		Assert.IsEmpty(await LinkedAsync(script, script.IndexOf("if", StringComparison.Ordinal) + 1));
		Assert.IsEmpty(await LinkedAsync(script, script.IndexOf("= 1", StringComparison.Ordinal)));
		Assert.IsEmpty(await LinkedAsync(script, script.IndexOf("comment", StringComparison.Ordinal) + 2));
		Assert.IsEmpty(await LinkedAsync("local lone = 1", 8));
	}

	private const string ValueScript =
		"local a = 1\nlocal s = \"x -- y\" -- note\nlocal n = nil\nprint(a, a)\nprint(obj.a)\nprint(n)\nlocal later = 2\nprint(later)";

	[TestMethod]
	public async Task InlineValues_ListEachLocalLiteralAsText_AndEachLaterUseOnceAsALookup_UpToTheStoppedLine()
	{
		int stopped = ValueScript.IndexOf("print(n)", StringComparison.Ordinal);

		IReadOnlyList<InlineValue> values = await ValuesAsync(ValueScript, range: new TextRange(0, ValueScript.Length), stopped);

		Assert.AreSequenceEqual(
			[
				(InlineValueKind.Text, "a = 1"),
				(InlineValueKind.Text, "s = \"x -- y\""),
				(InlineValueKind.Text, "n = nil"),
				(InlineValueKind.VariableLookup, "a"),
				(InlineValueKind.VariableLookup, "n"),
			],

			values.Select(value => (value.Kind, value.Text))
		);

		Assert.IsTrue(values.Where(value => value.Kind == InlineValueKind.VariableLookup).All(value => value.IsCaseSensitive));

		Assert.AreEqual(
			ValueScript.IndexOf("a, a", StringComparison.Ordinal),
			values[3].Range.Offset,
			"The first use on the line stands for the line."
		);
	}

	[TestMethod]
	public async Task InlineValues_AStoppedLocationInTheMiddleOfALine_ShowsTheWholeLine_AndNothingBelow()
	{
		int stopped = ValueScript.IndexOf("a, a", StringComparison.Ordinal) + 2;

		IReadOnlyList<InlineValue> values = await ValuesAsync(ValueScript, range: new TextRange(0, ValueScript.Length), stopped);

		Assert.AreEqual(4, values.Count);
		Assert.AreEqual("a", values[^1].Text);
		Assert.IsTrue(values.All(value => value.Range.Offset < ValueScript.IndexOf("print(obj.a)", StringComparison.Ordinal)));
	}

	[TestMethod]
	public async Task InlineValues_OnlyListTheValuesThatStartInsideTheRequestedRange()
	{
		int line = ValueScript.IndexOf("print(a, a)", StringComparison.Ordinal);

		IReadOnlyList<InlineValue> values = await ValuesAsync(
			ValueScript,
			range: new TextRange(line, "print(a, a)".Length),
			stoppedOffset: ValueScript.Length
		);

		Assert.AreEqual("a", Assert.ContainsSingle(values).Text);
	}

	[TestMethod]
	public void InlineValues_EvaluateAnswersFromTheDeclaredLiteral_AndNothingForAnUndeclaredName()
	{
		Assert.AreEqual("1", LocalValueProvider.Evaluate(ValueScript, "a"));
		Assert.AreEqual("\"x -- y\"", LocalValueProvider.Evaluate(ValueScript, "s"));
		Assert.AreEqual("nil", LocalValueProvider.Evaluate(ValueScript, "n"));
		Assert.IsNull(LocalValueProvider.Evaluate(ValueScript, "obj"));
		Assert.IsNull(LocalValueProvider.Evaluate("local f = compute()", "f"), "A call is no literal.");
	}

	private async Task<IReadOnlyList<InlineValue>> ValuesAsync(string script, TextRange range, int stoppedOffset)
	{
		IReadOnlyList<InlineValue>? answer = await new LocalValueProvider().GetInlineValuesAsync(
			new InlineValueRequest(
				documentUri: TestDocumentUris.Of("values.lua"),
				documentText: script,
				range,
				context: new InlineValueContext(FrameId: 1, StoppedLocation: new TextRange(stoppedOffset, 0))
			),

			TestContext.CancellationToken
		);

		return answer ?? [];
	}

	private async Task<IReadOnlyList<TextRange>> LinkedAsync(string script, int caret)
	{
		LinkedEditingRanges? answer = await new IdentifierLinkedEditingProvider().GetLinkedEditingRangesAsync(
			new LinkedEditingRangeRequest(TestDocumentUris.Of("linked.lua"), script, caret),
			TestContext.CancellationToken
		);

		return answer?.Ranges ?? [];
	}

	public TestContext TestContext { get; set; } = null!;

	private static string TempFile(string name) => Path.Combine(Path.GetTempPath(), name);

	private static string ApplyTo(string text, TextDocumentEdit documentEdit)
	{
		var lineMap = TextLineMap.Build(text);

		// The edits apply from the end of the text, so an earlier range keeps its offsets.
		foreach (TextEdit textEdit in documentEdit.TextEdits.OrderByDescending(textEdit => textEdit.Range.Start))
		{
			Assert.IsTrue(lineMap.TryGetOffsetRange(textEdit.Range, out TextRange range));
			text = text.Remove(range.Offset, range.Length).Insert(range.Offset, textEdit.NewText);
		}

		return text;
	}
}
