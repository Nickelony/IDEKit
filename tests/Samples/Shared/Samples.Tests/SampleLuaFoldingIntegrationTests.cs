using System.IO;
using Nickelony.Lsp.Lua;
using Nickelony.Lsp.Provider;
using Nickelony.Testing;
#if AVALONIA
using AvaloniaEdit;
using AvaloniaEdit.Folding;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Breadcrumbs;

namespace Nickelony.Samples.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Folding;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Breadcrumbs;

namespace Nickelony.Samples.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Folds a Lua script in the language session of the sample from the ranges of a real Lua language server.
/// </summary>
/// <remarks>
/// The archive is supplied by the developer, so the test is inconclusive
/// when <c>NICKELONY_LUA_LANGUAGE_SERVER_ARCHIVE</c> is unset or names no file.
/// </remarks>
[STATestClass]
[TestCategory(TestCategories.Integration)]
public sealed class SampleLuaFoldingIntegrationTests
{
	private const string Script = "local function greet(name)\n  return 'hello ' .. name\nend\n\nreturn greet\n";

	[TestMethod]
	public async Task ALuaScript_IsFoldedFromTheRangesOfTheRealLuaServer()
	{
		string? archivePath = Environment.GetEnvironmentVariable("NICKELONY_LUA_LANGUAGE_SERVER_ARCHIVE");

		if (archivePath is null || !File.Exists(archivePath))
		{
			Assert.Inconclusive(
				"Set NICKELONY_LUA_LANGUAGE_SERVER_ARCHIVE to the LuaLS archive you downloaded; this repository does not provide one."
			);
		}

		using var directory = new TemporaryFolder("sample-");

		string executable = LuaServerArchive.Resolve(archivePath, extractionFolderPath: Path.Combine(directory.Path, "server"));
		string filePath = Path.Combine(directory.Path, "folding.lua");

		File.WriteAllText(filePath, Script);

		await SampleTestHost.RunAsync(async () =>
		{
			using var server = new LanguageServerFeatureProvider(LuaLanguageServerProfileFactory.Create(), [directory.Path], executable);
			var editor = new TextEditor { Text = Script };

			server.OpenDocument(TestDocumentUris.Of(filePath), Script);

			using var session = new SampleLanguageSession(
				editor,
				features: SampleLanguageFeatures.FromServer(server),
				documentId: filePath,
				breadcrumbBar: new BreadcrumbBar(),
				theme: SampleThemes.Catalog.GetThemeOrDefault("Light"),
				hoverDelay: TimeSpan.FromMilliseconds(400),
				applyEditAsync: static _ => Task.FromResult(true)
			);

			await SampleTestHost.WaitUntilAsync(
				() => editor.TextArea.GetService(typeof(FoldingManager)) is FoldingManager { AllFoldings: var sections } && sections.Any(),
				"LuaLS answered no fold for the function.",
				timeoutMilliseconds: 60_000
			);

			FoldingSection fold = ((FoldingManager)editor.TextArea.GetService(typeof(FoldingManager))!).AllFoldings.First();

			// The server ends the range on the line before `end`, so the fold keeps the signature visible and hides the body.
			Assert.AreEqual("local function greet(name)".Length, fold.StartOffset);
			Assert.AreEqual("  return 'hello ' .. name", Script.Substring(fold.StartOffset + 1, fold.Length - 1));
		});
	}
}
