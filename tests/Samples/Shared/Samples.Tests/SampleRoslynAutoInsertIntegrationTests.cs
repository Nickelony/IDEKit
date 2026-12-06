using System.IO;
using Nickelony.CodeKit.LanguageFeatures.Formatting;
using Nickelony.Lsp.Provider;
using Nickelony.Lsp.Roslyn;
using Nickelony.Testing;
#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Breadcrumbs;

namespace Nickelony.Samples.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Breadcrumbs;

namespace Nickelony.Samples.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Writes the documentation comment skeleton in the language session of the sample when the third slash is typed,
/// from the answer of a real Roslyn language server.
/// </summary>
/// <remarks>
/// The server is supplied by the developer, so the test is inconclusive when <c>NICKELONY_ROSLYN_LANGUAGE_SERVER</c>
/// is unset or names no file.
/// </remarks>
[STATestClass]
[TestCategory(TestCategories.Integration)]
public sealed class SampleRoslynAutoInsertIntegrationTests
{
	private const string Source = "class C\n{\n    //\n    public int Add(int left, string right) => 1;\n}\n";

	// The caret stands after the two slashes of the comment line, so the typed slash is the third.
	private const int CaretAfterTwoSlashes = 16;

	[TestMethod]
	public async Task TheThirdSlash_WritesTheDocumentationSkeletonFromTheAnswerOfTheRealRoslynServer()
	{
		string? serverPath = Environment.GetEnvironmentVariable("NICKELONY_ROSLYN_LANGUAGE_SERVER");

		if (serverPath is null || !File.Exists(serverPath))
		{
			Assert.Inconclusive(
				"Set NICKELONY_ROSLYN_LANGUAGE_SERVER to the path of Microsoft.CodeAnalysis.LanguageServer.exe; this repository does not provide one."
			);
		}

		using var directory = new TemporaryFolder("sample-");

		string filePath = Path.Combine(directory.Path, "Probe.cs");

		File.WriteAllText(filePath, Source);

		await SampleTestHost.RunAsync(async () =>
		{
			using var server = new LanguageServerFeatureProvider(
				RoslynLanguageServerProfileFactory.Create(RoslynLanguage.CSharp),
				[directory.Path],
				serverPath
			);

			var editor = new TextEditor { Text = Source };
			var roslyn = new RoslynOnTypeFormattingProvider(server);

			server.OpenDocument(TestDocumentUris.Of(filePath), Source);

			// A server that started a moment ago answers nothing until it has loaded the document, and the typed slash asks once, so the test
			// waits until the server answers the same question before it types.
			await WaitUntilServerAnswersAsync(roslyn, filePath);

			using var session = new SampleLanguageSession(
				editor,
				features: SampleLanguageFeatures.FromServer(server, onTypeFormatting: roslyn),
				documentId: filePath,
				breadcrumbBar: new BreadcrumbBar(),
				theme: SampleThemes.Catalog.GetThemeOrDefault("Light"),
				hoverDelay: TimeSpan.FromMilliseconds(400),
				applyEditAsync: static _ => Task.FromResult(true)
			);

			editor.CaretOffset = CaretAfterTwoSlashes;
			editor.TextArea.PerformTextInput("/");

			await SampleTestHost.WaitUntilAsync(
				() => editor.Text.Contains("<summary>", StringComparison.Ordinal),
				"The Roslyn server wrote no documentation comment after the third slash.",
				timeoutMilliseconds: 60_000
			);

			Assert.Contains("/// </summary>", editor.Text);
			Assert.Contains("<param name=\"left\"></param>", editor.Text);
			Assert.Contains("<param name=\"right\"></param>", editor.Text);
			Assert.Contains("/// <returns></returns>", editor.Text);
			Assert.Contains("public int Add(int left, string right) => 1;", editor.Text);
		});
	}

	private static async Task WaitUntilServerAnswersAsync(RoslynOnTypeFormattingProvider roslyn, string filePath)
	{
		DateTime deadline = DateTime.UtcNow.AddSeconds(60);

		string withThirdSlash = Source.Insert(CaretAfterTwoSlashes, "/");

		while (
			await roslyn.GetOnTypeFormattingEditsAsync(
				new OnTypeFormattingRequest(
					documentUri: TestDocumentUris.Of(filePath),
					documentText: withThirdSlash,
					caretOffset: CaretAfterTwoSlashes + 1,
					triggerCharacter: "/",
					options: new FormattingOptions()
				)
			)
				is null
		)
		{
			Assert.IsLessThan(deadline, DateTime.UtcNow, "The Roslyn server answered no documentation comment.");
			await Task.Delay(250);
		}
	}
}
