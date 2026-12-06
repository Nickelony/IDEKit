using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia;
using AvaloniaEdit.Document;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf;
using ICSharpCode.AvalonEdit.Document;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies that the factory wires a document-symbol controller to a real text area. The request ordering is covered
/// by the controller tests, which run without an editor.
/// </summary>
/// <remarks>
/// The editors are never shown in a window, so the class also runs in a headless leg.
/// </remarks>
[STATestClass]
public sealed class DocumentSymbolControllerFactoryTests
{
	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("symbols-factory.lua");

	private static readonly DocumentSymbolControllerOptions s_fastOptions = DocumentSymbolControllerOptions.Default with
	{
		DebounceDelay = TimeSpan.FromMilliseconds(1.0),
	};

	[TestMethod]
	public void Create_AsksForTheSymbolsOfTheText_AndPublishesThem()
	{
		TextEditor editor = TestHost.CreateEditor("function f()\nend");
		var provider = new WholeTextProvider();

		using DocumentSymbolController controller = DocumentSymbolControllerFactory.Create(
			editor: editor.GetCodeEditor(),
			DocumentUri,
			provider,
			options: s_fastOptions
		);

		DispatcherTestHelpers.PumpUntil(() => controller.Snapshot.Symbols.Count == 1);

		Assert.AreEqual("function f()\nend", provider.Requests[0]);
		Assert.AreEqual(TextRange.FromBounds(0, 16), controller.Snapshot.Symbols[0].Range);
	}

	[TestMethod]
	public void AnEdit_AsksAgainWithTheNewText()
	{
		TextEditor editor = TestHost.CreateEditor("a");
		var provider = new WholeTextProvider();

		using DocumentSymbolController controller = DocumentSymbolControllerFactory.Create(
			editor: editor.GetCodeEditor(),
			DocumentUri,
			provider,
			options: s_fastOptions
		);

		DispatcherTestHelpers.PumpUntil(() => provider.Requests.Count == 1);

		editor.Document.Insert(1, "bc");

		DispatcherTestHelpers.PumpUntil(() => provider.Requests.Count == 2);

		Assert.AreEqual("abc", provider.Requests[1]);
	}

	[TestMethod]
	public void ReplacingTheDocument_ClearsTheSymbols_AndAsksNothingMore()
	{
		TextEditor editor = TestHost.CreateEditor("abc");
		var provider = new WholeTextProvider();

		using DocumentSymbolController controller = DocumentSymbolControllerFactory.Create(
			editor: editor.GetCodeEditor(),
			DocumentUri,
			provider,
			options: s_fastOptions
		);

		DispatcherTestHelpers.PumpUntil(() => controller.Snapshot.Symbols.Count == 1);

		editor.Document = new TextDocument("other");

		Assert.IsEmpty(controller.Snapshot.Symbols);

		editor.Document.Insert(0, "x");
		DispatcherTestHelpers.PumpFrames(TimeSpan.FromMilliseconds(100.0));

		Assert.HasCount(1, provider.Requests);
	}

	[TestMethod]
	public void Dispose_StopsFollowingTheEdits()
	{
		TextEditor editor = TestHost.CreateEditor("abc");
		var provider = new WholeTextProvider();

		DocumentSymbolController controller = DocumentSymbolControllerFactory.Create(
			editor: editor.GetCodeEditor(),
			DocumentUri,
			provider,
			options: s_fastOptions
		);

		DispatcherTestHelpers.PumpUntil(() => provider.Requests.Count == 1);

		controller.Dispose();
		editor.Document.Insert(0, "x");
		DispatcherTestHelpers.PumpFrames(TimeSpan.FromMilliseconds(100.0));

		Assert.HasCount(1, provider.Requests);
	}

	[TestMethod]
	public void Create_NullArguments_Throw()
	{
		TextEditor editor = TestHost.CreateEditor("abc");
		var provider = new WholeTextProvider();

		Assert.ThrowsExactly<ArgumentNullException>(() => DocumentSymbolControllerFactory.Create(null!, DocumentUri, provider));
		Assert.ThrowsExactly<ArgumentNullException>(() => DocumentSymbolControllerFactory.Create(editor.GetCodeEditor(), null!, provider));
		Assert.ThrowsExactly<ArgumentNullException>(() => DocumentSymbolControllerFactory.Create(editor.GetCodeEditor(), DocumentUri, null!));
	}

	/// <summary>Answers one symbol over the whole text of each request, and records the texts.</summary>
	private sealed class WholeTextProvider : IDocumentSymbolProvider
	{
		internal List<string> Requests { get; } = [];

		public Task<IReadOnlyList<DocumentSymbol>?> GetDocumentSymbolsAsync(
			DocumentSymbolRequest request,
			CancellationToken cancellationToken = default
		)
		{
			Requests.Add(request.DocumentText);

			IReadOnlyList<DocumentSymbol> symbols =
			[
				new DocumentSymbol("whole", DocumentSymbolKind.Function, TextRange.FromBounds(0, request.DocumentText.Length)),
			];

			return Task.FromResult<IReadOnlyList<DocumentSymbol>?>(symbols);
		}
	}
}
