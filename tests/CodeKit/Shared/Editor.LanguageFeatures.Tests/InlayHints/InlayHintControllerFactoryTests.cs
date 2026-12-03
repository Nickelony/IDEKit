using Nickelony.CodeKit.LanguageFeatures.Controllers.InlayHints;
using Nickelony.CodeKit.LanguageFeatures.InlayHints;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
using AvaloniaEdit.Document;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.InlayHints;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.LanguageFeatures.Wpf.InlayHints;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies the wiring of the inlay hint controller to a text area: which lines it asks for, when, and what it draws.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class InlayHintControllerFactoryTests
{
	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("hint-wiring-test.lua");

	private static readonly InlayHintControllerOptions s_options = InlayHintControllerOptions.Default with { DebounceDelay = TimeSpan.Zero };

	private static string Lines(int count) => string.Join('\n', Enumerable.Range(1, count).Select(number => $"call({number}, {number})"));

	[TestMethod]
	public void Create_AsksForTheShownLines_AndDrawsTheAnswerWithoutChangingTheText()
	{
		string source = Lines(5);
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(source);

		using (window)
		{
			var provider = new ScriptedProvider { Answer = [new InlayHint(5, "a:")] };
			InlayHintGenerator? generator = null;

			using InlayHintController controller = InlayHintControllerFactory.Create(
				textArea: editor.TextArea,
				DocumentUri,
				provider,
				configureGenerator: created => generator = created,
				options: s_options
			);

			editor.TextArea.TextView.EnsureVisualLines();
			DispatcherTestHelpers.PumpUntil(() => generator!.Hints.Count == 1);

			InlayHintRequest request = provider.Requests[0];

			Assert.AreEqual(DocumentUri, request.DocumentUri);
			Assert.AreEqual(source, request.DocumentText);
			Assert.AreEqual(new TextRange(0, source.Length), request.Range, "Five short lines are all on show.");
			Assert.AreEqual(source, editor.Text);
			Assert.Contains(generator!, editor.TextArea.TextView.ElementGenerators);
			Assert.Contains(generator!, editor.TextArea.TextView.LineTransformers);
		}
	}

	[TestMethod]
	public void Create_WithoutAMargin_AsksForTheLinesOnShowAlone()
	{
		string source = Lines(2_000);
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(source);

		using (window)
		{
			var provider = new ScriptedProvider();

			using InlayHintController controller = InlayHintControllerFactory.Create(
				textArea: editor.TextArea,
				DocumentUri,
				provider,
				overscanLines: 0,
				options: s_options
			);

			editor.TextArea.TextView.EnsureVisualLines();
			DispatcherTestHelpers.PumpUntil(() => provider.Requests.Count >= 1);

			TextRange range = provider.Requests[0].Range;

			Assert.AreEqual(0, range.Offset);
			Assert.IsLessThan(source.Length / 4, range.EndOffset, "Only the lines on show are asked for.");
		}
	}

	[TestMethod]
	public void AScroll_AsksForTheLinesThatCameIntoView()
	{
		string source = Lines(2_000);
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(source);

		using (window)
		{
			var provider = new ScriptedProvider();

			using InlayHintController controller = InlayHintControllerFactory.Create(
				textArea: editor.TextArea,
				DocumentUri,
				provider,
				overscanLines: 0,
				options: s_options
			);

			editor.TextArea.TextView.EnsureVisualLines();
			DispatcherTestHelpers.PumpUntil(() => provider.Requests.Count >= 1);

			int asked = provider.Requests.Count;

			editor.ScrollToLine(1_500);
			editor.TextArea.TextView.EnsureVisualLines();
			DispatcherTestHelpers.PumpUntil(() => provider.Requests.Count > asked);

			TextRange range = provider.Requests[^1].Range;
			int lineStart = editor.Document.GetLineByNumber(1_500).Offset;

			Assert.IsTrue(range.Offset <= lineStart && lineStart <= range.EndOffset, "The new range holds the line that was scrolled to.");
		}
	}

	[TestMethod]
	public void IsEnabled_False_RemovesTheHints_AndTrueDrawsThemAgain()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(Lines(3));

		using (window)
		{
			var provider = new ScriptedProvider { Answer = [new InlayHint(5, "a:")] };
			InlayHintGenerator? generator = null;

			using InlayHintController controller = InlayHintControllerFactory.Create(
				textArea: editor.TextArea,
				DocumentUri,
				provider,
				configureGenerator: created => generator = created,
				options: s_options
			);

			editor.TextArea.TextView.EnsureVisualLines();
			DispatcherTestHelpers.PumpUntil(() => generator!.Hints.Count == 1);

			controller.IsEnabled = false;
			Assert.IsEmpty(generator!.Hints);

			controller.IsEnabled = true;
			DispatcherTestHelpers.PumpUntil(() => generator.Hints.Count == 1);
		}
	}

	[TestMethod]
	public void AnEdit_AsksAgainWithTheNewText()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(Lines(3));

		using (window)
		{
			var provider = new ScriptedProvider();

			using InlayHintController controller = InlayHintControllerFactory.Create(
				textArea: editor.TextArea,
				DocumentUri,
				provider,
				options: s_options
			);

			editor.TextArea.TextView.EnsureVisualLines();
			DispatcherTestHelpers.PumpUntil(() => provider.Requests.Count >= 1);

			int asked = provider.Requests.Count;

			editor.Document.Insert(0, "xx");
			editor.TextArea.TextView.EnsureVisualLines();
			DispatcherTestHelpers.PumpUntil(() => provider.Requests.Count > asked);

			Assert.StartsWith("xx", provider.Requests[^1].DocumentText);
		}
	}

	[TestMethod]
	public void ReplacingTheDocument_RemovesTheHints_AndAsksNothingMore()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(Lines(3));

		using (window)
		{
			var provider = new ScriptedProvider { Answer = [new InlayHint(5, "a:")] };
			InlayHintGenerator? generator = null;

			using InlayHintController controller = InlayHintControllerFactory.Create(
				textArea: editor.TextArea,
				DocumentUri,
				provider,
				configureGenerator: created => generator = created,
				options: s_options
			);

			editor.TextArea.TextView.EnsureVisualLines();
			DispatcherTestHelpers.PumpUntil(() => generator!.Hints.Count == 1);

			int asked = provider.Requests.Count;

			editor.Document = new TextDocument("other text");
			DispatcherTestHelpers.PumpUntilIdle();

			Assert.IsEmpty(generator!.Hints);
			Assert.HasCount(asked, provider.Requests);
		}
	}

	[TestMethod]
	public void Dispose_RemovesTheGeneratorAndStopsListening()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(Lines(3));

		using (window)
		{
			var provider = new ScriptedProvider();
			InlayHintGenerator? generator = null;

			InlayHintController controller = InlayHintControllerFactory.Create(
				textArea: editor.TextArea,
				DocumentUri,
				provider,
				configureGenerator: created => generator = created,
				options: s_options
			);

			editor.TextArea.TextView.EnsureVisualLines();
			DispatcherTestHelpers.PumpUntilIdle();

			controller.Dispose();
			controller.Dispose();

			Assert.DoesNotContain(generator!, editor.TextArea.TextView.ElementGenerators);
			Assert.DoesNotContain(generator!, editor.TextArea.TextView.LineTransformers);

			int asked = provider.Requests.Count;

			editor.Document.Insert(0, "x");
			DispatcherTestHelpers.PumpUntilIdle();

			Assert.HasCount(asked, provider.Requests);
		}
	}

	[TestMethod]
	public void Create_RejectsMissingArgumentsAndANegativeMargin()
	{
		TextEditor editor = TestHost.CreateEditor(Lines(1));
		var provider = new ScriptedProvider();

		Assert.ThrowsExactly<ArgumentNullException>(() => InlayHintControllerFactory.Create(textArea: null!, DocumentUri, provider));
		Assert.ThrowsExactly<ArgumentNullException>(() => InlayHintControllerFactory.Create(editor.TextArea, documentUri: null!, provider));
		Assert.ThrowsExactly<ArgumentNullException>(() => InlayHintControllerFactory.Create(editor.TextArea, DocumentUri, provider: null!));

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			InlayHintControllerFactory.Create(textArea: editor.TextArea, DocumentUri, provider, overscanLines: -1)
		);
	}

	private sealed class ScriptedProvider : IInlayHintProvider
	{
		internal List<InlayHintRequest> Requests { get; } = [];

		internal IReadOnlyList<InlayHint>? Answer { get; set; } = [];

		public Task<IReadOnlyList<InlayHint>?> GetInlayHintsAsync(InlayHintRequest request, CancellationToken cancellationToken = default)
		{
			Requests.Add(request);
			return Task.FromResult(Answer);
		}
	}
}
