using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentHighlights;
using Nickelony.CodeKit.LanguageFeatures.DocumentHighlights;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIAEDIT
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.DocumentHighlights;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.LanguageFeatures.Wpf.DocumentHighlights;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIAEDIT

/// <summary>Verifies the wiring of the document highlight controller to a text area: what it asks, when, and what it draws.</summary>
/// <remarks>
/// The editors are never shown in a window, so the class also runs in a headless leg.
/// </remarks>
[STATestClass]
public sealed class DocumentHighlightControllerFactoryTests
{
	private const string Source = "local count = 1\ncount = count + 1";

	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("highlight-wiring-test.lua");

	private static readonly DocumentHighlightControllerOptions s_options = DocumentHighlightControllerOptions.Default with { SettleDelay = TimeSpan.Zero };

	private static readonly DocumentHighlight[] s_count =
	[
		new(TextRange.FromBounds(6, 11), DocumentHighlightKind.Write),
		new(TextRange.FromBounds(16, 21), DocumentHighlightKind.Write),
	];

	[TestMethod]
	public void Create_AsksWithTheTextAndTheCaret_AndDrawsTheAnswerInTheBackgroundLayer()
	{
		TextEditor editor = TestHost.CreateEditor(Source);
		editor.CaretOffset = 8;
		var provider = new ScriptedProvider { Answer = s_count };
		DocumentHighlightRenderer? renderer = null;

		using DocumentHighlightController controller = DocumentHighlightControllerFactory.Create(
			textArea: editor.TextArea,
			DocumentUri,
			provider,
			configureRenderer: created => renderer = created,
			options: s_options
		);

		Assert.IsNotNull(renderer);
		Assert.Contains(renderer, editor.TextArea.TextView.BackgroundRenderers);

		DispatcherTestHelpers.PumpUntil(() => renderer.Highlights.Count == 2);

		DocumentHighlightRequest request = Assert.ContainsSingle(provider.Requests);

		Assert.AreEqual(DocumentUri, request.DocumentUri);
		Assert.AreEqual(Source, request.DocumentText);
		Assert.AreEqual(8, request.CaretOffset);
		Assert.AreSequenceEqual(s_count, [.. renderer.Highlights]);
	}

	[TestMethod]
	public void ACaretMoveOutOfTheSymbol_RemovesTheMarks_AndAsksAgainWhereTheCaretRests()
	{
		TextEditor editor = TestHost.CreateEditor(Source);
		editor.CaretOffset = 8;
		var provider = new ScriptedProvider { Answer = s_count };
		DocumentHighlightRenderer? renderer = null;

		using DocumentHighlightController controller = DocumentHighlightControllerFactory.Create(
			textArea: editor.TextArea,
			DocumentUri,
			provider,
			configureRenderer: created => renderer = created,
			options: s_options
		);

		DispatcherTestHelpers.PumpUntil(() => renderer!.Highlights.Count == 2);

		// The caret stays inside the symbol, so the marks stay.
		provider.Answer = [];
		editor.CaretOffset = 9;

		Assert.HasCount(2, renderer!.Highlights);

		editor.CaretOffset = 14;
		Assert.IsEmpty(renderer.Highlights);

		DispatcherTestHelpers.PumpUntil(() => provider.Requests.Count >= 2);

		Assert.AreEqual(14, provider.Requests[^1].CaretOffset);
	}

	[TestMethod]
	public void AnEdit_RemovesTheMarksAtOnce_AndAsksAboutTheNewText()
	{
		TextEditor editor = TestHost.CreateEditor(Source);
		editor.CaretOffset = 8;
		var provider = new ScriptedProvider { Answer = s_count };
		DocumentHighlightRenderer? renderer = null;

		using DocumentHighlightController controller = DocumentHighlightControllerFactory.Create(
			textArea: editor.TextArea,
			DocumentUri,
			provider,
			configureRenderer: created => renderer = created,
			options: s_options
		);

		DispatcherTestHelpers.PumpUntil(() => renderer!.Highlights.Count == 2);

		provider.Answer = [];
		editor.Document.Insert(0, "x");

		Assert.IsEmpty(renderer!.Highlights);

		DispatcherTestHelpers.PumpUntil(() => provider.Requests.Count >= 2);

		Assert.AreEqual("x" + Source, provider.Requests[^1].DocumentText);
	}

	[TestMethod]
	public void ReplacingTheDocument_RemovesTheMarks_AndAsksNothingMore()
	{
		TextEditor editor = TestHost.CreateEditor(Source);
		editor.CaretOffset = 8;
		var provider = new ScriptedProvider { Answer = s_count };
		DocumentHighlightRenderer? renderer = null;

		using DocumentHighlightController controller = DocumentHighlightControllerFactory.Create(
			textArea: editor.TextArea,
			DocumentUri,
			provider,
			configureRenderer: created => renderer = created,
			options: s_options
		);

		DispatcherTestHelpers.PumpUntil(() => renderer!.Highlights.Count == 2);

		editor.Document = new TextDocument("other text");
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsEmpty(renderer!.Highlights);
		Assert.HasCount(1, provider.Requests);
	}

	[TestMethod]
	public void Dispose_RemovesTheRendererAndStopsListening()
	{
		TextEditor editor = TestHost.CreateEditor(Source);
		var provider = new ScriptedProvider();
		DocumentHighlightRenderer? renderer = null;

		DocumentHighlightController controller = DocumentHighlightControllerFactory.Create(
			textArea: editor.TextArea,
			DocumentUri,
			provider,
			configureRenderer: created => renderer = created,
			options: s_options
		);

		DispatcherTestHelpers.PumpUntilIdle();

		controller.Dispose();
		controller.Dispose();

		Assert.DoesNotContain(renderer!, editor.TextArea.TextView.BackgroundRenderers);

		int asked = provider.Requests.Count;

		editor.CaretOffset = 3;
		editor.Document.Insert(0, "x");
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.HasCount(asked, provider.Requests);
	}

	[TestMethod]
	public void TheRenderer_KeepsTheOccurrencesItWasGiven_AndRejectsMissingBrushesAndLists()
	{
		TextEditor editor = TestHost.CreateEditor(Source);
		var renderer = new DocumentHighlightRenderer(editor.TextArea.TextView);

		renderer.SetHighlights(s_count);

		Assert.AreSequenceEqual(s_count, [.. renderer.Highlights]);
		Assert.AreEqual(KnownLayer.Background, renderer.Layer);

		Assert.ThrowsExactly<ArgumentNullException>(() => renderer.SetHighlights(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => renderer.ReadBrush = null!);
		Assert.ThrowsExactly<ArgumentNullException>(() => renderer.WriteBrush = null!);
		Assert.ThrowsExactly<ArgumentNullException>(() => renderer.TextBrush = null!);
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new DocumentHighlightRenderer(null!));
	}

	[TestMethod]
	public void Create_RejectsMissingArguments()
	{
		TextEditor editor = TestHost.CreateEditor(Source);
		var provider = new ScriptedProvider();

		Assert.ThrowsExactly<ArgumentNullException>(() => DocumentHighlightControllerFactory.Create(null!, DocumentUri, provider));
		Assert.ThrowsExactly<ArgumentNullException>(() => DocumentHighlightControllerFactory.Create(editor.TextArea, null!, provider));
		Assert.ThrowsExactly<ArgumentNullException>(() => DocumentHighlightControllerFactory.Create(editor.TextArea, DocumentUri, null!));
	}

	private sealed class ScriptedProvider : IDocumentHighlightProvider
	{
		internal List<DocumentHighlightRequest> Requests { get; } = [];

		internal IReadOnlyList<DocumentHighlight> Answer { get; set; } = [];

		public Task<IReadOnlyList<DocumentHighlight>> GetDocumentHighlightsAsync(DocumentHighlightRequest request, CancellationToken cancellationToken = default)
		{
			Requests.Add(request);
			return Task.FromResult(Answer);
		}
	}
}
