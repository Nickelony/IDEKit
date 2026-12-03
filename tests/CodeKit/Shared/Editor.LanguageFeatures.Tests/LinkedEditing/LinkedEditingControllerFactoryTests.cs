using Nickelony.CodeKit.LanguageFeatures.Controllers.LinkedEditing;
using Nickelony.CodeKit.LanguageFeatures.LinkedEditing;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
using AvaloniaEdit.Document;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.DocumentHighlights;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.LinkedEditing;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.LanguageFeatures.Wpf.DocumentHighlights;
using Nickelony.CodeKit.LanguageFeatures.Wpf.LinkedEditing;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies the wiring of the linked editing controller to an editor: the typed edit reaches the other ranges
/// in one undo step.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class LinkedEditingControllerFactoryTests
{
	// The name stands at 0 to 4, 7 to 11 and 14 to 18.
	private const string Source = "name = name + name";

	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("linked-wiring-test.lua");

	private static readonly LinkedEditingControllerOptions s_options = LinkedEditingControllerOptions.Default with { DebounceDelay = TimeSpan.Zero };

	private static readonly TextRange[] s_names = [new(0, 4), new(7, 4), new(14, 4)];

	private static (LinkedEditingController Controller, ScriptedProvider Provider, DocumentHighlightRenderer Renderer) CreateLinked(
		TextEditor editor,
		int caret
	)
	{
		var provider = new ScriptedProvider { Answer = new LinkedEditingRanges(s_names) };
		DocumentHighlightRenderer? renderer = null;

		editor.CaretOffset = caret;

		LinkedEditingController controller = LinkedEditingControllerFactory.Create(
			editor,
			DocumentUri,
			provider,
			configureRenderer: created => renderer = created,
			options: s_options
		);

		DispatcherTestHelpers.PumpUntil(() => controller.LinkedRanges.Count == 3);

		return (controller, provider, renderer!);
	}

	[TestMethod]
	public void TypingInOneRange_WritesTheOthers_AsOneUndoStep()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(Source);

		using (window)
		{
			(LinkedEditingController controller, _, _) = CreateLinked(editor, caret: 4);

			using (controller)
			{
				editor.TextArea.PerformTextInput("x");

				Assert.AreEqual("namex = namex + namex", editor.Text);
				Assert.AreSequenceEqual([new TextRange(0, 5), new TextRange(8, 5), new TextRange(16, 5)], controller.LinkedRanges);

				editor.Undo();

				Assert.AreEqual(Source, editor.Text, "The typed character and the linked edits are one undo step.");
			}
		}
	}

	[TestMethod]
	public void TypingInTheLastRange_KeepsTheCaretAfterTheTypedCharacter()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(Source);

		using (window)
		{
			(LinkedEditingController controller, _, _) = CreateLinked(editor, caret: 18);

			using (controller)
			{
				editor.TextArea.PerformTextInput("z");

				Assert.AreEqual("namez = namez + namez", editor.Text);
				Assert.AreEqual(editor.Text.Length, editor.CaretOffset, "The edits before the caret move it along with the text.");
				Assert.HasCount(3, controller.LinkedRanges);

				editor.TextArea.PerformTextInput("w");

				Assert.AreEqual("namezw = namezw + namezw", editor.Text);
			}
		}
	}

	[TestMethod]
	public void ATypedSpace_EndsTheLinking_AndLeavesTheOtherRangesAlone()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(Source);

		using (window)
		{
			(LinkedEditingController controller, _, _) = CreateLinked(editor, caret: 4);

			using (controller)
			{
				editor.TextArea.PerformTextInput(" ");

				Assert.AreEqual("name  = name + name", editor.Text);
				Assert.IsEmpty(controller.LinkedRanges);
			}
		}
	}

	[TestMethod]
	public void TheCaretLeavingTheRanges_EndsTheLinking_AndTheRangesAreShadedWhileLinked()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(Source);

		using (window)
		{
			(LinkedEditingController controller, _, DocumentHighlightRenderer renderer) = CreateLinked(editor, caret: 2);

			using (controller)
			{
				Assert.AreSequenceEqual(s_names, renderer.Highlights.Select(highlight => highlight.Range));

				editor.CaretOffset = 5;

				Assert.IsEmpty(controller.LinkedRanges);
				Assert.IsEmpty(renderer.Highlights);
			}
		}
	}

	[TestMethod]
	public void TheCaretLeavingTheRangesDuringAnUpdateThatChangesNoText_EndsTheLinkingWhenTheUpdateFinishes()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(Source);

		using (window)
		{
			(LinkedEditingController controller, _, _) = CreateLinked(editor, caret: 2);

			using (controller)
			{
				editor.Document.BeginUpdate();
				editor.CaretOffset = 5;
				editor.Document.EndUpdate();

				// No text changed, so only the end of the update can deliver the caret move.
				Assert.IsEmpty(controller.LinkedRanges);
			}
		}
	}

	[TestMethod]
	public void IsEnabled_False_TypingEditsOnlyTheRangeTheCaretIsIn()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(Source);

		using (window)
		{
			(LinkedEditingController controller, _, _) = CreateLinked(editor, caret: 4);

			using (controller)
			{
				controller.IsEnabled = false;

				editor.TextArea.PerformTextInput("x");

				Assert.AreEqual("namex = name + name", editor.Text);
			}
		}
	}

	[TestMethod]
	public void ReplacingTheDocument_EndsTheLinking_AndAsksNothingMore()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(Source);

		using (window)
		{
			(LinkedEditingController controller, ScriptedProvider provider, _) = CreateLinked(editor, caret: 2);

			using (controller)
			{
				int asked = provider.Requests.Count;

				editor.Document = new TextDocument("other text");
				DispatcherTestHelpers.PumpUntilIdle();

				Assert.IsEmpty(controller.LinkedRanges);
				Assert.HasCount(asked, provider.Requests);
			}
		}
	}

	[TestMethod]
	public void Dispose_RemovesTheRendererAndStopsListening()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(Source);

		using (window)
		{
			(LinkedEditingController controller, ScriptedProvider provider, DocumentHighlightRenderer renderer) = CreateLinked(editor, caret: 2);

			controller.Dispose();
			controller.Dispose();

			Assert.DoesNotContain(renderer, editor.TextArea.TextView.BackgroundRenderers);

			int asked = provider.Requests.Count;

			editor.TextArea.PerformTextInput("x");
			DispatcherTestHelpers.PumpUntilIdle();

			Assert.HasCount(asked, provider.Requests);
			Assert.AreEqual("naxme = name + name", editor.Text);
		}
	}

	[TestMethod]
	public void Create_RejectsMissingArguments()
	{
		TextEditor editor = TestHost.CreateEditor(Source);
		var provider = new ScriptedProvider();

		Assert.ThrowsExactly<ArgumentNullException>(() => LinkedEditingControllerFactory.Create(editor: null!, DocumentUri, provider));
		Assert.ThrowsExactly<ArgumentNullException>(() => LinkedEditingControllerFactory.Create(editor, documentUri: null!, provider));
		Assert.ThrowsExactly<ArgumentNullException>(() => LinkedEditingControllerFactory.Create(editor, DocumentUri, provider: null!));
	}

	private sealed class ScriptedProvider : ILinkedEditingRangeProvider
	{
		internal List<LinkedEditingRangeRequest> Requests { get; } = [];

		internal LinkedEditingRanges? Answer { get; set; }

		public Task<LinkedEditingRanges?> GetLinkedEditingRangesAsync(
			LinkedEditingRangeRequest request,
			CancellationToken cancellationToken = default
		)
		{
			Requests.Add(request);
			return Task.FromResult(Answer);
		}
	}
}
