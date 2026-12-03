using System.IO;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.Lsp.Lua;
using Nickelony.Lsp.Provider;
using Nickelony.Testing;
#if AVALONIA
using AvaloniaEdit;
using AvaloniaEdit.Document;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;

namespace Nickelony.Samples.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

namespace Nickelony.Samples.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Commits the function snippet of a real Lua language server into an indented line and steps through its tabstops.
/// </summary>
/// <remarks>
/// The archive is supplied by the developer, so the test is inconclusive
/// when <c>NICKELONY_LUA_LANGUAGE_SERVER_ARCHIVE</c> is unset or names no file.
/// </remarks>
[STATestClass]
[TestCategory(TestCategories.Integration)]
public sealed class SampleLuaSnippetIntegrationTests
{
	// The first line gives the document its line terminator, and the second line is indented by two spaces.
	private const string Script = "local function run()\n  fun";

	[TestMethod]
	public async Task TheFunctionSnippetOfTheRealLuaServer_CommitsIndentedAndKeepsItsTabstops()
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
		string filePath = Path.Combine(directory.Path, "snippet.lua");

		File.WriteAllText(filePath, Script);

		await SampleTestHost.RunAsync(async () =>
		{
			using var server = new LanguageServerFeatureProvider(LuaLanguageServerProfileFactory.Create(), [directory.Path], executable);
			var editor = new TextEditor { Text = Script };

			server.OpenDocument(TestDocumentUris.Of(filePath), Script);

			CompletionItem? snippet = null;
			DateTime deadline = DateTime.UtcNow.AddSeconds(60);

			while (snippet is null)
			{
				IReadOnlyList<CompletionItem> items = await server.GetCompletionItemsAsync(
					new CompletionRequest(TestDocumentUris.Of(filePath), Script, Script.Length)
				);

				snippet = items.FirstOrDefault(static item =>
					item.InsertTextFormat == CompletionInsertTextFormat.Snippet
					&& item.InsertText.StartsWith("function", StringComparison.Ordinal)
					&& item.InsertText.Contains('\n')
				);

				if (snippet is null)
				{
					Assert.IsLessThan(deadline, DateTime.UtcNow, "LuaLS offered no multi-line function snippet.");
					await Task.Delay(250);
				}
			}

			new CompletionItemAdapter(snippet).Complete(
				editor.TextArea,
				new TextSegment { StartOffset = Script.Length - 3, Length = 3 },
				EventArgs.Empty
			);

			string[] lines = editor.Text.Split('\n');

			// The continuation lines took the two spaces of the line the snippet landed on.
			Assert.HasCount(4, lines);
			Assert.StartsWith("  function ", lines[1]);
			Assert.StartsWith("  ", lines[2]);
			Assert.AreEqual("  end", lines[3]);

			// The first tabstop sits after the keyword, and typing replaces it in snippet mode.
			Assert.IsFalse(editor.TextArea.StackedInputHandlers.IsEmpty, "The commit left the editor out of snippet mode.");
			Assert.AreEqual("local function run()\n  function ".Length, editor.TextArea.Caret.Offset);

			editor.TextArea.PerformTextInput("go");

			Assert.StartsWith("  function go(", editor.Text.Split('\n')[1]);
		});
	}
}
