using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentColors;
using Nickelony.CodeKit.LanguageFeatures.DocumentColors;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Testing;
using Nickelony.Toolkit.ColorSpaces;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
using AvaloniaEdit.Document;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.DocumentColors;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.LanguageFeatures.Wpf.DocumentColors;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies the wiring of the document color controller to an editor: what it asks for, what it draws and how it writes
/// a presentation.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class DocumentColorControllerFactoryTests
{
	private const string Source = "local c = \"#ff8000\"\nlocal d = 1";

	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("color-wiring-test.lua");

	private static readonly DocumentColorControllerOptions s_options = DocumentColorControllerOptions.Default with { DebounceDelay = TimeSpan.Zero };

	private static readonly DocumentColor s_orange = new(new TextRange(11, 7), RgbColor.FromArgb(ArgbColor.FromRgb(255, 128, 0)));

	[TestMethod]
	public void Create_AsksForTheDocument_AndDrawsTheAnswerWithoutChangingTheText()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(Source);

		using (window)
		{
			var provider = new ScriptedProvider { Answer = [s_orange] };
			DocumentColorGenerator? generator = null;

			using DocumentColorController controller = DocumentColorControllerFactory.Create(
				editor,
				DocumentUri,
				provider,
				configureGenerator: created => generator = created,
				options: s_options
			);

			editor.TextArea.TextView.EnsureVisualLines();
			DispatcherTestHelpers.PumpUntil(() => generator!.Colors.Count == 1);

			Assert.AreEqual(new DocumentColorRequest(DocumentUri, Source), provider.Requests[0]);
			Assert.AreEqual(Source, editor.Text);
			Assert.Contains(generator!, editor.TextArea.TextView.ElementGenerators);
		}
	}

	[TestMethod]
	public void AnEdit_AsksAgainWithTheNewText()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(Source);

		using (window)
		{
			var provider = new ScriptedProvider();

			using DocumentColorController controller = DocumentColorControllerFactory.Create(editor, DocumentUri, provider, options: s_options);

			DispatcherTestHelpers.PumpUntil(() => provider.Requests.Count >= 1);

			int asked = provider.Requests.Count;

			editor.Document.Insert(0, "xx");
			DispatcherTestHelpers.PumpUntil(() => provider.Requests.Count > asked);

			Assert.StartsWith("xx", provider.Requests[^1].DocumentText);
		}
	}

	[TestMethod]
	public void IsEnabled_False_RemovesTheSwatches_AndTrueDrawsThemAgain()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(Source);

		using (window)
		{
			var provider = new ScriptedProvider { Answer = [s_orange] };
			DocumentColorGenerator? generator = null;

			using DocumentColorController controller = DocumentColorControllerFactory.Create(
				editor,
				DocumentUri,
				provider,
				configureGenerator: created => generator = created,
				options: s_options
			);

			DispatcherTestHelpers.PumpUntil(() => generator!.Colors.Count == 1);

			controller.IsEnabled = false;
			Assert.IsEmpty(generator!.Colors);

			controller.IsEnabled = true;
			DispatcherTestHelpers.PumpUntil(() => generator.Colors.Count == 1);
		}
	}

	[TestMethod]
	public void ApplyingAPresentation_WritesItsEditsIntoTheDocument_AsOneUndoStep()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(Source);

		using (window)
		{
			var provider = new ScriptedProvider { Answer = [s_orange] };
			DocumentColorGenerator? generator = null;

			using DocumentColorController controller = DocumentColorControllerFactory.Create(
				editor,
				DocumentUri,
				provider,
				configureGenerator: created => generator = created,
				options: s_options
			);

			DispatcherTestHelpers.PumpUntil(() => generator!.Colors.Count == 1);

			Task<IReadOnlyList<ColorPresentation>> asking = controller.GetPresentationsAsync(generator!.Colors[0]);
			DispatcherTestHelpers.PumpUntil(() => asking.IsCompleted);

			ColorPresentation presentation = asking.Result[0];

			Assert.IsTrue(controller.TryApplyPresentation(presentation));
			Assert.AreEqual("-- colors\nlocal c = \"rgb(255, 128, 0)\"\nlocal d = 1", editor.Text);

			editor.Undo();

			Assert.AreEqual(Source, editor.Text, "The edit and the additional edit are one undo step.");
		}
	}

	[TestMethod]
	public void ApplyingAPresentation_OfASeparatePresenterOfTheOptions_WritesItsEditsIntoTheDocument()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(Source);

		using (window)
		{
			var colors = new ColorsOnlyProvider([s_orange]);
			DocumentColorGenerator? generator = null;

			using DocumentColorController controller = DocumentColorControllerFactory.Create(
				editor,
				DocumentUri,
				colors,
				configureGenerator: created => generator = created,
				options: s_options with { PresentationProvider = new ScriptedProvider() }
			);

			DispatcherTestHelpers.PumpUntil(() => generator!.Colors.Count == 1);

			Task<IReadOnlyList<ColorPresentation>> asking = controller.GetPresentationsAsync(generator!.Colors[0]);
			DispatcherTestHelpers.PumpUntil(() => asking.IsCompleted);

			Assert.IsTrue(controller.TryApplyPresentation(Assert.ContainsSingle(asking.Result)));
			Assert.AreEqual("-- colors\nlocal c = \"rgb(255, 128, 0)\"\nlocal d = 1", editor.Text);
		}
	}

	[TestMethod]
	public void WithoutASeparatePresenter_AColorProviderThatCannotPresent_ListsNoPresentations()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(Source);

		using (window)
		{
			DocumentColorGenerator? generator = null;

			using DocumentColorController controller = DocumentColorControllerFactory.Create(
				editor,
				DocumentUri,
				new ColorsOnlyProvider([s_orange]),
				configureGenerator: created => generator = created,
				options: s_options
			);

			DispatcherTestHelpers.PumpUntil(() => generator!.Colors.Count == 1);

			Task<IReadOnlyList<ColorPresentation>> asking = controller.GetPresentationsAsync(generator!.Colors[0]);
			DispatcherTestHelpers.PumpUntil(() => asking.IsCompleted);

			Assert.IsEmpty(asking.Result);
		}
	}

	[TestMethod]
	public void ApplyingAPresentationWhoseEditsOverlap_ChangesNothing()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(Source);

		using (window)
		{
			var provider = new ScriptedProvider { Answer = [s_orange], Overlapping = true };
			DocumentColorGenerator? generator = null;

			using DocumentColorController controller = DocumentColorControllerFactory.Create(
				editor,
				DocumentUri,
				provider,
				configureGenerator: created => generator = created,
				options: s_options
			);

			DispatcherTestHelpers.PumpUntil(() => generator!.Colors.Count == 1);

			Task<IReadOnlyList<ColorPresentation>> asking = controller.GetPresentationsAsync(generator!.Colors[0]);
			DispatcherTestHelpers.PumpUntil(() => asking.IsCompleted);

			Assert.IsFalse(controller.TryApplyPresentation(asking.Result[0]));
			Assert.AreEqual(Source, editor.Text);
		}
	}

	[TestMethod]
	public void ReplacingTheDocument_RemovesTheSwatches_AndAsksNothingMore()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(Source);

		using (window)
		{
			var provider = new ScriptedProvider { Answer = [s_orange] };
			DocumentColorGenerator? generator = null;

			using DocumentColorController controller = DocumentColorControllerFactory.Create(
				editor,
				DocumentUri,
				provider,
				configureGenerator: created => generator = created,
				options: s_options
			);

			DispatcherTestHelpers.PumpUntil(() => generator!.Colors.Count == 1);

			int asked = provider.Requests.Count;

			editor.Document = new TextDocument("other text");
			DispatcherTestHelpers.PumpUntilIdle();

			Assert.IsEmpty(generator!.Colors);
			Assert.HasCount(asked, provider.Requests);
		}
	}

	[TestMethod]
	public void Dispose_RemovesTheGeneratorAndStopsListening()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(Source);

		using (window)
		{
			var provider = new ScriptedProvider();
			DocumentColorGenerator? generator = null;

			DocumentColorController controller = DocumentColorControllerFactory.Create(
				editor,
				DocumentUri,
				provider,
				configureGenerator: created => generator = created,
				options: s_options
			);

			DispatcherTestHelpers.PumpUntilIdle();

			controller.Dispose();
			controller.Dispose();

			Assert.DoesNotContain(generator!, editor.TextArea.TextView.ElementGenerators);

			int asked = provider.Requests.Count;

			editor.Document.Insert(0, "x");
			DispatcherTestHelpers.PumpUntilIdle();

			Assert.HasCount(asked, provider.Requests);
		}
	}

	[TestMethod]
	public void Create_RejectsMissingArguments()
	{
		TextEditor editor = TestHost.CreateEditor(Source);
		var provider = new ScriptedProvider();

		Assert.ThrowsExactly<ArgumentNullException>(() => DocumentColorControllerFactory.Create(editor: null!, DocumentUri, provider));
		Assert.ThrowsExactly<ArgumentNullException>(() => DocumentColorControllerFactory.Create(editor, documentUri: null!, provider));
		Assert.ThrowsExactly<ArgumentNullException>(() => DocumentColorControllerFactory.Create(editor, DocumentUri, provider: null!));
	}

	private sealed class ColorsOnlyProvider(IReadOnlyList<DocumentColor> colors) : IDocumentColorProvider
	{
		public Task<IReadOnlyList<DocumentColor>?> GetDocumentColorsAsync(DocumentColorRequest request, CancellationToken cancellationToken = default) =>
			Task.FromResult<IReadOnlyList<DocumentColor>?>(colors);
	}

	private sealed class ScriptedProvider : IDocumentColorProvider, IColorPresentationProvider
	{
		internal List<DocumentColorRequest> Requests { get; } = [];

		internal IReadOnlyList<DocumentColor>? Answer { get; set; } = [];

		internal bool Overlapping { get; init; }

		public Task<IReadOnlyList<DocumentColor>?> GetDocumentColorsAsync(DocumentColorRequest request, CancellationToken cancellationToken = default)
		{
			Requests.Add(request);
			return Task.FromResult(Answer);
		}

		public Task<IReadOnlyList<ColorPresentation>> GetColorPresentationsAsync(
			ColorPresentationRequest request,
			CancellationToken cancellationToken = default
		)
		{
			var edit = new TextIncrementalEdit(request.Range, "rgb(255, 128, 0)");

			// The second edit lies inside the range of the first, so the batch cannot be applied.
			TextIncrementalEdit additional = Overlapping
				? new TextIncrementalEdit(new TextRange(request.Range.Offset + 1, 2), "zz")
				: new TextIncrementalEdit(new TextRange(0, 0), "-- colors\n");

			return Task.FromResult<IReadOnlyList<ColorPresentation>>([
				new ColorPresentation("rgb(255, 128, 0)", edit) { AdditionalTextEdits = [additional] },
			]);
		}
	}
}
