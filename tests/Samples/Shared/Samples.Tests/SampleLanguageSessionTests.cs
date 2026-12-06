using System.IO;
using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.CodeLenses;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.DocumentLinks;
using Nickelony.CodeKit.LanguageFeatures.Folding;
using Nickelony.CodeKit.LanguageFeatures.Formatting;
using Nickelony.CodeKit.LanguageFeatures.InlineCompletions;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;
using Nickelony.Lsp.Lua;
using Nickelony.Lsp.Provider;
using Nickelony.Lsp.Roslyn;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
using AvaloniaEdit.Folding;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Breadcrumbs;
using Nickelony.Testing;

namespace Nickelony.Samples.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Folding;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Breadcrumbs;

namespace Nickelony.Samples.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers the language session of a sample editor that no window shows: the diagnostics it pulls or has pushed,
/// and the formatting it applies.
/// </summary>
[STATestClass]
public sealed class SampleLanguageSessionTests
{
	[TestMethod]
	public async Task Diagnostics_OfTheInProcessProvider_FollowAnEditAndArriveAgainAfterItSettles()
	{
		await SampleTestHost.RunAsync(async () =>
		{
			var editor = new TextEditor { Text = "prnt(1)" };

			using var session = new SampleLanguageSession(
				editor,
				features: SampleLanguageFeatures.CreateLua(openDocuments: () => []),
				documentId: TempFile("pull-test.lua"),
				breadcrumbBar: new BreadcrumbBar(),
				theme: SampleThemes.Catalog.GetThemeOrDefault("Light"),
				hoverDelay: TimeSpan.FromMilliseconds(400),
				applyEditAsync: static _ => Task.FromResult(true)
			);

			DiagnosticsController? diagnostics = session.Diagnostics;
			Assert.IsNotNull(diagnostics);

			await SampleTestHost.WaitUntilAsync(() => diagnostics.Current.Count == 1, "The provider's diagnostic did not arrive.");

			Diagnostic unknown = diagnostics.Current[0];
			editor.Document.Insert(0, "\n");

			// The underline moved with "prnt" at once, and the pull after the edit settles reports it at its new offset.
			Diagnostic? moved = diagnostics.FindAt(1);

			Assert.IsNotNull(moved);
			Assert.AreEqual(unknown.Message, moved.Message);
			Assert.AreEqual(new TextRange(1, 4), moved.Range);

			await SampleTestHost.WaitUntilAsync(
				() => diagnostics.Current.Count == 1 && diagnostics.Current[0].Range.Offset == 1,
				"The pull after the edit did not arrive."
			);
		});
	}

	[TestMethod]
	public async Task Diagnostics_PushedByASource_UnderlineAndFollowTheirText()
	{
		await SampleTestHost.RunAsync(async () =>
		{
			var editor = new TextEditor { Text = "prnt(1)" };
			var source = new FakeDiagnosticsSource();

			using var session = new SampleLanguageSession(
				editor,

				features: SampleLanguageFeatures.None with
				{
					DiagnosticsSource = source,
				},

				documentId: TempFile("push-test.lua"),
				breadcrumbBar: new BreadcrumbBar(),
				theme: SampleThemes.Catalog.GetThemeOrDefault("Light"),
				hoverDelay: TimeSpan.FromMilliseconds(400),
				applyEditAsync: static _ => Task.FromResult(true)
			);

			DiagnosticsController? diagnostics = session.Diagnostics;
			Assert.IsNotNull(diagnostics);

			source.Raise(
				TestDocumentUris.Of(TempFile("push-test.lua")),
				[new Diagnostic(DiagnosticSeverity.Warning, "Undefined global 'prnt'.", new TextRange(0, 4))]
			);

			await SampleTestHost.WaitUntilAsync(() => diagnostics.Current.Count == 1, "The pushed diagnostic did not arrive.");

			editor.Document.Insert(0, "\n");

			Assert.AreEqual(new TextRange(1, 4), diagnostics.FindAt(1)?.Range);
			Assert.IsNull(diagnostics.FindAt(0));
		});
	}

	[TestMethod]
	public async Task Session_ForFeaturesWithoutDiagnostics_CreatesNoDiagnosticsController()
	{
		await SampleTestHost.RunAsync(() =>
		{
			var editor = new TextEditor { Text = "plain text" };

			using var session = new SampleLanguageSession(
				editor,
				features: SampleLanguageFeatures.None,
				documentId: TempFile("notes.txt"),
				breadcrumbBar: new BreadcrumbBar(),
				theme: SampleThemes.Catalog.GetThemeOrDefault("Light"),
				hoverDelay: TimeSpan.FromMilliseconds(400),
				applyEditAsync: static _ => Task.FromResult(true)
			);

			Assert.IsNull(session.Diagnostics);
			return Task.CompletedTask;
		});
	}

	[TestMethod]
	public async Task Folding_OfAMarkdownFile_FoldsTheSectionBelowEachHeading_AndDisposeRemovesTheMargin()
	{
		await SampleTestHost.RunAsync(async () =>
		{
			var editor = new TextEditor { Text = "# One\ntext\n\n## Two\ntext\n" };

			var session = new SampleLanguageSession(
				editor,
				features: SampleLanguageFeatures.CreateMarkdown(),
				documentId: TempFile("folding-test.md"),
				breadcrumbBar: new BreadcrumbBar(),
				theme: SampleThemes.Catalog.GetThemeOrDefault("Light"),
				hoverDelay: TimeSpan.FromMilliseconds(400),
				applyEditAsync: static _ => Task.FromResult(true)
			);

			Assert.IsNotNull(session.Folding);

			await SampleTestHost.WaitUntilAsync(
				() => editor.TextArea.GetService(typeof(FoldingManager)) is FoldingManager { AllFoldings: var sections } && sections.Count() == 2,
				"The folds of the headings did not arrive."
			);

			session.Dispose();

			Assert.IsNull(editor.TextArea.GetService(typeof(FoldingManager)));
		});
	}

	[TestMethod]
	public async Task Folding_OfAServerSession_ComesFromTheProviderOfThatServer()
	{
		await SampleTestHost.RunAsync(async () =>
		{
			var editor = new TextEditor { Text = "function f()\n  return 1\nend\n" };

			using var session = new SampleLanguageSession(
				editor,

				features: SampleLanguageFeatures.None with
				{
					Folding = new FakeFoldingRangeProvider(new FoldingRange(0, 2)),
				},

				documentId: TempFile("folding-server.lua"),
				breadcrumbBar: new BreadcrumbBar(),
				theme: SampleThemes.Catalog.GetThemeOrDefault("Light"),
				hoverDelay: TimeSpan.FromMilliseconds(400),
				applyEditAsync: static _ => Task.FromResult(true)
			);

			await SampleTestHost.WaitUntilAsync(
				() => editor.TextArea.GetService(typeof(FoldingManager)) is FoldingManager { AllFoldings: var sections } && sections.Count() == 1,
				"The fold of the function did not arrive."
			);
		});
	}

	[TestMethod]
	public async Task DocumentHighlights_OfAServerSession_MarkTheSymbolAtTheCaretAndLeaveWithTheCaret()
	{
		await SampleTestHost.RunAsync(async () =>
		{
			var editor = new TextEditor { Text = "local count = 1\ncount = count + 1" };
			editor.CaretOffset = 8;

			using var session = new SampleLanguageSession(
				editor,

				features: SampleLanguageFeatures.None with
				{
					DocumentHighlights = new FakeDocumentHighlightProvider(new TextRange(6, 5), new TextRange(16, 5), new TextRange(24, 5)),
				},

				documentId: TempFile("highlight-server.lua"),
				breadcrumbBar: new BreadcrumbBar(),
				theme: SampleThemes.Catalog.GetThemeOrDefault("Light"),
				hoverDelay: TimeSpan.FromMilliseconds(400),
				applyEditAsync: static _ => Task.FromResult(true)
			);

			SampleDocumentHighlights highlights = session.Highlights ?? throw new InvalidOperationException("The session shows no highlights.");

			await SampleTestHost.WaitUntilAsync(() => highlights.Current.Count == 3, "The occurrences of the symbol did not arrive.");

			editor.CaretOffset = 14;

			Assert.IsEmpty(highlights.Current);
		});
	}

	[TestMethod]
	public async Task DocumentLinks_OfASession_ArriveForTheDocumentAndOpenTheTargetOfTheLinkAtTheCaret()
	{
		await SampleTestHost.RunAsync(async () =>
		{
			var editor = new TextEditor { Text = "local util = require('lib.util')" };
			var target = TestDocumentUris.Of(TempFile("lib/util.lua"));
			var opened = new List<DocumentUri>();

			using var session = new SampleLanguageSession(
				editor,

				features: SampleLanguageFeatures.None with
				{
					DocumentLinks = new FakeDocumentLinkProvider(new DocumentLink(new TextRange(22, 8), target)),
				},

				documentId: TempFile("links-server.lua"),
				breadcrumbBar: new BreadcrumbBar(),
				theme: SampleThemes.Catalog.GetThemeOrDefault("Light"),
				hoverDelay: TimeSpan.FromMilliseconds(400),
				applyEditAsync: static _ => Task.FromResult(true),

				openLinkAsync: (uri, _) =>
				{
					opened.Add(uri);
					return Task.FromResult(true);
				}
			);

			SampleDocumentLinks links = session.Links ?? throw new InvalidOperationException("The session shows no links.");

			await SampleTestHost.WaitUntilAsync(() => links.Current.Count == 1, "The links did not arrive.");

			editor.CaretOffset = 0;

			Assert.IsFalse(await links.OpenAtCaretAsync());
			Assert.IsEmpty(opened);

			editor.CaretOffset = 25;

			Assert.IsTrue(await links.OpenAtCaretAsync());
			Assert.AreSame(target, Assert.ContainsSingle(opened));
		});
	}

	[TestMethod]
	public async Task DocumentLinks_WithoutAnOpener_ReportTheTargetAsNotOpened()
	{
		await SampleTestHost.RunAsync(async () =>
		{
			var editor = new TextEditor { Text = "local util = require('lib.util')" };

			using var session = new SampleLanguageSession(
				editor,

				features: SampleLanguageFeatures.None with
				{
					DocumentLinks = new FakeDocumentLinkProvider(
						new DocumentLink(new TextRange(22, 8), TestDocumentUris.Of(TempFile("lib/util.lua")))
					),
				},

				documentId: TempFile("links-unopened.lua"),
				breadcrumbBar: new BreadcrumbBar(),
				theme: SampleThemes.Catalog.GetThemeOrDefault("Light"),
				hoverDelay: TimeSpan.FromMilliseconds(400),
				applyEditAsync: static _ => Task.FromResult(true)
			);

			SampleDocumentLinks links = session.Links ?? throw new InvalidOperationException("The session shows no links.");

			await SampleTestHost.WaitUntilAsync(() => links.Current.Count == 1, "The links did not arrive.");

			editor.CaretOffset = 25;
			Assert.IsFalse(await links.OpenAtCaretAsync());
		});
	}

	[TestMethod]
	public void FromServer_TakesTheDocumentLinksFromTheServerProvider()
	{
		using var server = new LanguageServerFeatureProvider(
			LuaLanguageServerProfileFactory.Create(),
			workspaceRootFolderPaths: [],
			serverExecutablePath: null
		);

		Assert.AreSame(server, SampleLanguageFeatures.FromServer(server).DocumentLinks);
		Assert.IsInstanceOfType<RequireLinkProvider>(SampleLanguageFeatures.CreateLua(openDocuments: () => []).DocumentLinks);
		Assert.IsNull(SampleLanguageFeatures.None.DocumentLinks);
	}

	[TestMethod]
	public void FromServer_TakesTheDocumentColorsFromTheServerProvider_AsASiblingContract()
	{
		using var server = new LanguageServerFeatureProvider(
			LuaLanguageServerProfileFactory.Create(),
			workspaceRootFolderPaths: [],
			serverExecutablePath: null
		);

		Assert.AreSame(server, SampleLanguageFeatures.FromServer(server).DocumentColors);
		Assert.IsInstanceOfType<HexColorProvider>(SampleLanguageFeatures.CreateLua(openDocuments: () => []).DocumentColors);
		Assert.IsNull(SampleLanguageFeatures.None.DocumentColors);
	}

	[TestMethod]
	public async Task Colors_OfASession_DrawTheAnswer_AndCanBeTurnedOffAndOn()
	{
		await SampleTestHost.RunAsync(async () =>
		{
			var editor = new TextEditor { Text = "local c = \"#ff8000\"" };

			using var session = new SampleLanguageSession(
				editor,

				features: SampleLanguageFeatures.None with
				{
					DocumentColors = new HexColorProvider(),
				},

				documentId: TempFile("colors.lua"),
				breadcrumbBar: new BreadcrumbBar(),
				theme: SampleThemes.Catalog.GetThemeOrDefault("Light"),
				hoverDelay: TimeSpan.FromMilliseconds(400),
				applyEditAsync: static _ => Task.FromResult(true)
			);

			SampleColors colors = session.Colors ?? throw new InvalidOperationException("The session shows no colors.");

			Assert.IsTrue(colors.IsEnabled);
			await SampleTestHost.WaitUntilAsync(() => colors.Current.Count == 1, "The color of the string did not arrive.");

			colors.IsEnabled = false;

			Assert.IsFalse(colors.IsEnabled);
			Assert.IsEmpty(colors.Current);

			colors.IsEnabled = true;

			await SampleTestHost.WaitUntilAsync(() => colors.Current.Count == 1, "The color did not come back.");
		});
	}

	[TestMethod]
	public void FromServer_TakesTheInlineValuesFromTheServerProvider_AsASiblingContract()
	{
		using var server = new LanguageServerFeatureProvider(
			LuaLanguageServerProfileFactory.Create(),
			workspaceRootFolderPaths: [],
			serverExecutablePath: null
		);

		Assert.AreSame(server, SampleLanguageFeatures.FromServer(server).InlineValues);
		Assert.IsInstanceOfType<LocalValueProvider>(SampleLanguageFeatures.CreateLua(openDocuments: () => []).InlineValues);
		Assert.IsNull(SampleLanguageFeatures.None.InlineValues);
	}

	[TestMethod]
	public void FromServer_TakesTheLinkedEditingFromTheServerProvider_AsASiblingContract()
	{
		using var server = new LanguageServerFeatureProvider(
			LuaLanguageServerProfileFactory.Create(),
			workspaceRootFolderPaths: [],
			serverExecutablePath: null
		);

		Assert.AreSame(server, SampleLanguageFeatures.FromServer(server).LinkedEditing);
		Assert.IsInstanceOfType<IdentifierLinkedEditingProvider>(SampleLanguageFeatures.CreateLua(openDocuments: () => []).LinkedEditing);
		Assert.IsNull(SampleLanguageFeatures.None.LinkedEditing);
	}

	[TestMethod]
	public async Task LinkedEditing_OfASession_RenamesTheOtherOccurrencesWhileTheUserTypes_WhenTurnedOn()
	{
		await SampleTestHost.RunAsync(async () =>
		{
			var editor = new TextEditor { Text = "local total = 0\ntotal = total + 1" };

			using var session = new SampleLanguageSession(
				editor,

				features: SampleLanguageFeatures.None with
				{
					LinkedEditing = new IdentifierLinkedEditingProvider(),
				},

				documentId: TempFile("linked.lua"),
				breadcrumbBar: new BreadcrumbBar(),
				theme: SampleThemes.Catalog.GetThemeOrDefault("Light"),
				hoverDelay: TimeSpan.FromMilliseconds(400),
				applyEditAsync: static _ => Task.FromResult(true)
			);

			SampleLinkedEditing linked = session.Linked ?? throw new InvalidOperationException("The session links nothing.");

			linked.IsEnabled = true;
			editor.CaretOffset = "local total".Length;

			await SampleTestHost.WaitUntilAsync(() => linked.Current.Count == 3, "The ranges of the name did not arrive.");

			editor.TextArea.PerformTextInput("s");

			Assert.AreEqual("local totals = 0\ntotals = totals + 1", editor.Text);

			linked.IsEnabled = false;
			Assert.IsEmpty(linked.Current);

			editor.TextArea.PerformTextInput("x");
			Assert.AreEqual("local totalsx = 0\ntotals = totals + 1", editor.Text);
		});
	}

	[TestMethod]
	public void FromServer_TakesTheInlayHintsFromTheServerProvider_AsASiblingContract()
	{
		using var server = new LanguageServerFeatureProvider(
			LuaLanguageServerProfileFactory.Create(),
			workspaceRootFolderPaths: [],
			serverExecutablePath: null
		);

		Assert.AreSame(server, SampleLanguageFeatures.FromServer(server).InlayHints);
		Assert.IsInstanceOfType<ParameterNameHintProvider>(SampleLanguageFeatures.CreateLua(openDocuments: () => []).InlayHints);
		Assert.IsNull(SampleLanguageFeatures.None.InlayHints);
	}

	[TestMethod]
	public void FromServer_TakesTheCodeLensesFromTheServerProvider_AsASiblingContract()
	{
		using var server = new LanguageServerFeatureProvider(
			LuaLanguageServerProfileFactory.Create(),
			workspaceRootFolderPaths: [],
			serverExecutablePath: null
		);

		Assert.AreSame(server, SampleLanguageFeatures.FromServer(server).CodeLenses);
		Assert.IsInstanceOfType<FunctionReferenceLensProvider>(SampleLanguageFeatures.CreateLua(openDocuments: () => []).CodeLenses);
		Assert.IsNull(SampleLanguageFeatures.None.CodeLenses);
	}

	[TestMethod]
	public async Task CodeLenses_OfASession_RunTheirCommandThroughTheWindow_AndALensWithoutAServerRunnerRunsNothingElse()
	{
		await SampleTestHost.RunAsync(async () =>
		{
			var editor = new TextEditor { Text = "local function a() end\na()" };
			var ran = new List<string>();

			using var session = new SampleLanguageSession(
				editor,

				features: SampleLanguageFeatures.None with
				{
					CodeLenses = new FunctionReferenceLensProvider(),
				},

				documentId: TempFile("lenses.lua"),
				breadcrumbBar: new BreadcrumbBar(),
				theme: SampleThemes.Catalog.GetThemeOrDefault("Light"),
				hoverDelay: TimeSpan.FromMilliseconds(400),
				applyEditAsync: static _ => Task.FromResult(true),
				runCommand: ran.Add
			);

			SampleCodeLenses lenses = session.Lenses ?? throw new InvalidOperationException("The session shows no lenses.");

			await SampleTestHost.WaitUntilAsync(() => lenses.Current.Count == 1, "The lenses did not arrive.");

			editor.CaretOffset = 0;

			Assert.IsTrue(await lenses.RunAsync(lenses.Current[0]));
			Assert.AreEqual(15, editor.CaretOffset, "The lens moves the caret to its declaration before it runs the search.");
			Assert.AreSequenceEqual([SampleCommandIds.FindReferences], ran);

			// A command of a language server needs a provider that runs it, which the in-process provider is not.
			var foreign = new CodeLens(new TextRange(0, 0), "x", new CodeActionCommand("x", "server.command"));

			Assert.IsFalse(await lenses.RunAsync(foreign));
			Assert.HasCount(1, ran);
		});
	}

	[TestMethod]
	public async Task CodeLenses_OfASession_ShowTheReferencesOfTheDeclarationThatTheLensOfARoslynServerNames()
	{
		await SampleTestHost.RunAsync(async () =>
		{
			var editor = new TextEditor { Text = "local function a() end\nlocal function b() end" };
			var ran = new List<string>();

			string document = TempFile("peek.lua");

			using var session = new SampleLanguageSession(
				editor,

				features: SampleLanguageFeatures.None with
				{
					CodeLenses = new FunctionReferenceLensProvider(),
				},

				documentId: document,
				breadcrumbBar: new BreadcrumbBar(),
				theme: SampleThemes.Catalog.GetThemeOrDefault("Light"),
				hoverDelay: TimeSpan.FromMilliseconds(400),
				applyEditAsync: static _ => Task.FromResult(true),
				runCommand: ran.Add
			);

			SampleCodeLenses lenses = session.Lenses ?? throw new InvalidOperationException("The session shows no lenses.");

			// The server lists the command with the document and the position of the name, and executes nothing for it.
			object[] arguments =
			[
				JsonSerializer.SerializeToElement(DocumentUri.FromLocalPath(document).ToString()),
				JsonSerializer.SerializeToElement(new { line = 1, character = 15 }),
			];

			var lens = new CodeLens(
				new TextRange(0, 0),
				"1 reference",
				new CodeActionCommand("1 reference", RoslynClientCommandReader.PeekReferencesCommandName, arguments)
			);

			Assert.IsTrue(await lenses.RunAsync(lens));

			Assert.AreEqual(
				editor.Text.IndexOf("b()", StringComparison.Ordinal),
				editor.CaretOffset,
				"The caret goes to the name of the declaration."
			);

			Assert.AreSequenceEqual([SampleCommandIds.FindReferences], ran);
		});
	}

	[TestMethod]
	public async Task InlayHints_OfASession_CanBeTurnedOffAndOn_WithoutLosingTheSession()
	{
		await SampleTestHost.RunAsync(() =>
		{
			var editor = new TextEditor { Text = "local function f(a) end\nf(1)" };

			using var session = new SampleLanguageSession(
				editor,

				features: SampleLanguageFeatures.None with
				{
					InlayHints = new FakeInlayHintProvider(),
				},

				documentId: TempFile("hints.lua"),
				breadcrumbBar: new BreadcrumbBar(),
				theme: SampleThemes.Catalog.GetThemeOrDefault("Light"),
				hoverDelay: TimeSpan.FromMilliseconds(400),
				applyEditAsync: static _ => Task.FromResult(true)
			);

			SampleInlayHints hints = session.Hints ?? throw new InvalidOperationException("The session shows no hints.");

			Assert.IsTrue(hints.IsEnabled);
			Assert.IsEmpty(hints.Current);

			hints.IsEnabled = false;
			Assert.IsFalse(hints.IsEnabled);

			hints.IsEnabled = true;
			Assert.IsTrue(hints.IsEnabled);

			return Task.CompletedTask;
		});
	}

	[TestMethod]
	public void FromServer_TakesTheInlineCompletionsFromTheServerProvider_AsASiblingContract()
	{
		using var server = new LanguageServerFeatureProvider(
			LuaLanguageServerProfileFactory.Create(),
			workspaceRootFolderPaths: [],
			serverExecutablePath: null
		);

		Assert.AreSame(server, SampleLanguageFeatures.FromServer(server).InlineCompletions);
		Assert.IsInstanceOfType<TemplateInlineCompletionProvider>(SampleLanguageFeatures.CreateLua(openDocuments: () => []).InlineCompletions);
		Assert.IsNull(SampleLanguageFeatures.None.InlineCompletions);
	}

	[TestMethod]
	public async Task InlineCompletions_OfASession_ShowTheFadedTextOfAnAnswer_AndCanBeTurnedOffAndOn()
	{
		await SampleTestHost.RunAsync(async () =>
		{
			var editor = new TextEditor { Text = "fo" };

			using var session = new SampleLanguageSession(
				editor,

				features: SampleLanguageFeatures.None with
				{
					InlineCompletions = new TemplateInlineCompletionProvider(),
				},

				documentId: TempFile("inline.lua"),
				breadcrumbBar: new BreadcrumbBar(),
				theme: SampleThemes.Catalog.GetThemeOrDefault("Light"),
				hoverDelay: TimeSpan.FromMilliseconds(400),
				applyEditAsync: static _ => Task.FromResult(true)
			);

			SampleInlineCompletions completions =
				session.InlineCompletions ?? throw new InvalidOperationException("The session shows no inline completions.");

			Assert.IsTrue(completions.IsEnabled);
			Assert.IsNull(completions.Current);

			editor.TextArea.Caret.Offset = 2;
			completions.Trigger();

			await SampleTestHost.WaitUntilAsync(() => completions.Current is not null, because: "the template provider answers the request");

			Assert.AreEqual("r i = 1, 10 do end", completions.Current!.Value.Text);
			Assert.AreEqual("fo", editor.Text);

			completions.IsEnabled = false;

			Assert.IsFalse(completions.IsEnabled);
			Assert.IsNull(completions.Current);
		});
	}

	[TestMethod]
	public void FromServer_TakesTheDocumentHighlightsFromTheServerProvider()
	{
		using var server = new LanguageServerFeatureProvider(
			LuaLanguageServerProfileFactory.Create(),
			workspaceRootFolderPaths: [],
			serverExecutablePath: null
		);

		Assert.AreSame(server, SampleLanguageFeatures.FromServer(server).DocumentHighlights);
		Assert.IsNotNull(SampleLanguageFeatures.CreateLua(openDocuments: () => []).DocumentHighlights);
	}

	[TestMethod]
	public void FromServer_TakesTheFoldingRangesFromTheServerProvider()
	{
		using var server = new LanguageServerFeatureProvider(
			LuaLanguageServerProfileFactory.Create(),
			workspaceRootFolderPaths: [],
			serverExecutablePath: null
		);

		Assert.AreSame(server, SampleLanguageFeatures.FromServer(server).Folding);
		Assert.IsNotNull(SampleLanguageFeatures.CreateLua(openDocuments: () => []).Folding);
	}

	[TestMethod]
	public async Task Session_ForFeaturesWithoutFolding_CreatesNoFoldingMargin()
	{
		await SampleTestHost.RunAsync(() =>
		{
			var editor = new TextEditor { Text = "plain text" };

			using var session = new SampleLanguageSession(
				editor,
				features: SampleLanguageFeatures.None,
				documentId: TempFile("notes.txt"),
				breadcrumbBar: new BreadcrumbBar(),
				theme: SampleThemes.Catalog.GetThemeOrDefault("Light"),
				hoverDelay: TimeSpan.FromMilliseconds(400),
				applyEditAsync: static _ => Task.FromResult(true)
			);

			Assert.IsNull(session.Folding);
			Assert.IsNull(editor.TextArea.GetService(typeof(FoldingManager)));

			return Task.CompletedTask;
		});
	}

	[TestMethod]
	public async Task Format_WithAFormattingProvider_AppliesItsEdits()
	{
		await SampleTestHost.RunAsync(async () =>
		{
			var editor = new TextEditor { Text = "print(1)   " };

			SampleLanguageFeatures features = SampleLanguageFeatures.CreateLua(openDocuments: () => []) with
			{
				Formatting = new FakeFormattingProvider(),
			};

			using var session = new SampleLanguageSession(
				editor,
				features,
				documentId: TempFile("format-test.lua"),
				breadcrumbBar: new BreadcrumbBar(),
				theme: SampleThemes.Catalog.GetThemeOrDefault("Light"),
				hoverDelay: TimeSpan.FromMilliseconds(400),
				applyEditAsync: static _ => Task.FromResult(true)
			);

			Assert.IsTrue(session.Formatting.CanFormat);
			Assert.AreEqual(FormattingOutcome.Applied, await session.Formatting.FormatAsync());
			Assert.AreEqual("print(1)", editor.Text);
		});
	}

	private static string TempFile(string name) => Path.Combine(Path.GetTempPath(), name);
}
