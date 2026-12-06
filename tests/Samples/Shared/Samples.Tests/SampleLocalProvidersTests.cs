using System.IO;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentHighlights;
using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Folding;
using Nickelony.CodeKit.LanguageFeatures.DocumentHighlights;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Folding;

#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Covers the providers that need no language server: which documents get them, what they answer, and that a server
/// replaces them.
/// </summary>
[STATestClass]
public sealed class SampleLocalProvidersTests
{
	private static async Task<IReadOnlyList<CompletionItem>> CompleteAsync(SamplePane pane, int caretOffset)
	{
		return await pane.Session.Features.Completion!.GetCompletionItemsAsync(
			new CompletionRequest(TestDocumentUris.Of(pane.FilePath), pane.Editor.Text, caretOffset)
		);
	}

	private static async Task<IReadOnlyList<FoldingRange>> FoldAsync(SamplePane pane) =>
		(await pane.Session.Features.Folding!.GetFoldingRangesAsync(new FoldingRangeRequest(TestDocumentUris.Of(pane.FilePath), pane.Editor.Text)))!;

	private static async Task<IReadOnlyList<DocumentSymbol>> OutlineAsync(SamplePane pane)
	{
		IReadOnlyList<DocumentSymbol>? outline = await pane.Session.Features.DocumentSymbols!.GetDocumentSymbolsAsync(
			new DocumentSymbolRequest(TestDocumentUris.Of(pane.FilePath), pane.Editor.Text)
		);

		return outline ?? throw new InvalidOperationException("The provider answered nothing.");
	}

	[TestMethod]
	public async Task ACSharpFile_WithNoServer_ShowsEachProviderThatNeedsNone()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = await workbench.Tabs.OpenAsync(workbench.Files.CSharpPath);
				SampleLanguageFeatures features = pane.Session.Features;

				Assert.IsInstanceOfType<WordCompletionProvider>(features.Completion);
				Assert.IsInstanceOfType<StructuralFoldingRangeProvider>(features.Folding);
				Assert.IsInstanceOfType<RegexDocumentSymbolProvider>(features.DocumentSymbols);
				Assert.IsInstanceOfType<WordDocumentHighlightProvider>(features.DocumentHighlights);

				// The words of the file, which the caret does not touch.
				string[] words = [.. (await CompleteAsync(pane, caretOffset: pane.Editor.Text.Length)).Select(item => item.Label)];
				CollectionAssert.IsSubsetOf(new[] { "Greeter", "Greet", "Console" }, words);

				// The class and its two methods, found by regular expressions and nested by indentation.
				DocumentSymbol greeter = (await OutlineAsync(pane)).Single(symbol => symbol.Name == "Greeter");
				Assert.AreSequenceEqual(["Greet", "Main"], [.. greeter.Children.Select(symbol => symbol.Name)]);

				// The curly brackets of the class fold it, from the line of its opening brace.
				Assert.IsTrue((await FoldAsync(pane)).Any(range => range.StartLine == 4));

				// The occurrences of Greet: its declaration and its call.
				int caret = pane.Editor.Text.IndexOf("Greet(string", StringComparison.Ordinal) + 2;

				IReadOnlyList<DocumentHighlight> marks = await features.DocumentHighlights!.GetDocumentHighlightsAsync(
					new DocumentHighlightRequest(TestDocumentUris.Of(pane.FilePath), pane.Editor.Text, caret)
				);

				Assert.IsGreaterThanOrEqualTo(2, marks.Count);
			}
		);
	}

	[TestMethod]
	public async Task TheSettingsFile_ListsItsKeysAndFoldsItsObject()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.SettingsPane();

				CollectionAssert.IsSubsetOf(
					new[] { "theme", "fontSize", "tabSize" },
					(await OutlineAsync(pane)).Select(symbol => symbol.Name).ToArray()
				);

				Assert.IsTrue((await FoldAsync(pane)).Any(range => range.StartLine == 0));

				// The checks of the settings file stay beside the providers that need no server.
				Assert.IsNotNull(pane.Session.Features.Diagnostics);
				Assert.IsNotNull(pane.Session.Features.CodeActions);
			}
		);
	}

	[TestMethod]
	public async Task ALuaFile_WithNoServer_FoldsByItsConfigurationAndOffersTheWordsOfTheOpenLuaFiles()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();
				await workbench.Tabs.OpenAsync(Path.Combine(directory.Path, "lib", "util.lua"));

				Assert.IsInstanceOfType<StructuralFoldingRangeProvider>(pane.Session.Features.Folding);
				Assert.IsInstanceOfType<WordDocumentHighlightProvider>(pane.Session.Features.DocumentHighlights);

				// The function greet folds by its indentation, up to the line before its end.
				Assert.IsTrue(
					(await FoldAsync(pane)).Any(range =>
						range.StartLine
						== pane.Editor.Text.Split('\n').ToList().FindIndex(line => line.StartsWith("local function greet", StringComparison.Ordinal))
					)
				);

				// A word that only the other Lua file holds.
				string[] words = [.. (await CompleteAsync(pane, caretOffset: pane.Editor.Text.Length)).Select(item => item.Label)];

				Assert.Contains("shout", words);
				Assert.Contains("greet", words);
			}
		);
	}

	[TestMethod]
	public async Task ALuaRegionMarker_FoldsTheLinesBetweenItsMarkers()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();
				pane.Editor.Text = "-- region helpers\nlocal a = 1\nlocal b = 2\n-- endregion\nprint(a)\n";

				FoldingRange range = Assert.ContainsSingle(await FoldAsync(pane));

				Assert.AreEqual((0, 3), (range.StartLine, range.EndLine));
				Assert.AreEqual(FoldingRangeKind.Region, range.Kind);
			}
		);
	}

	[TestMethod]
	public async Task ARunningServer_AnswersInsteadOfTheProvidersThatNeedNone_AndStoppingItBringsThemBack()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = await workbench.Tabs.OpenAsync(workbench.Files.CSharpPath);

				// The provider starts the server lazily, so a missing executable fails only on the first request, which this test never sends.
				await workbench.Servers.UseRoslynServerAsync(Path.Combine(directory.Path, "no-such-server.exe"));

				Assert.IsNotInstanceOfType<WordCompletionProvider>(pane.Session.Features.Completion);
				Assert.IsNotInstanceOfType<StructuralFoldingRangeProvider>(pane.Session.Features.Folding);
				Assert.IsNotInstanceOfType<RegexDocumentSymbolProvider>(pane.Session.Features.DocumentSymbols);
				Assert.IsNotInstanceOfType<WordDocumentHighlightProvider>(pane.Session.Features.DocumentHighlights);

				await workbench.Servers.UseRoslynServerAsync(null);

				Assert.IsInstanceOfType<WordCompletionProvider>(pane.Session.Features.Completion);
				Assert.IsInstanceOfType<StructuralFoldingRangeProvider>(pane.Session.Features.Folding);
			}
		);
	}

	[TestMethod]
	public void APlainTextOrMarkdownDocument_KeepsItsOwnProvidersOnly()
	{
		Assert.IsNull(SampleLanguageFeatures.None.Completion);
		Assert.IsInstanceOfType<MarkdownHeadingFoldingProvider>(SampleLanguageFeatures.CreateMarkdown().Folding);
		Assert.IsNull(SampleLanguageFeatures.CreateMarkdown().Completion);
	}
}
