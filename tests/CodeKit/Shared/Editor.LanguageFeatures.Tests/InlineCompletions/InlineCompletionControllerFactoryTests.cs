using Nickelony.CodeKit.LanguageFeatures.Controllers.InlineCompletions;
using Nickelony.CodeKit.LanguageFeatures.InlineCompletions;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using Avalonia.Input;
using AvaloniaEdit;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.InlineCompletions;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Input;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.LanguageFeatures.Wpf.InlineCompletions;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies the wiring of the inline completion controller to a text area: what it draws, what a key
/// does and what an edit keeps.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class InlineCompletionControllerFactoryTests
{
	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("inline-wiring-test.lua");

	private static readonly InlineCompletionControllerOptions s_options = InlineCompletionControllerOptions.Default with
	{
		DebounceDelay = TimeSpan.Zero,
	};

	private static (TextEditor Editor, HostWindow Window, InlineCompletionController Controller, InlineCompletionGenerator Generator) CreateShowing(
		string text = "fo",
		bool handleKeys = true
	)
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(text);
		InlineCompletionGenerator? generator = null;

		editor.TextArea.Caret.Offset = text.Length;

		var provider = new ScriptedProvider
		{
			Answer =
			[
				new InlineCompletionItem("for i = 1, 10 do end", new TextRange(0, 2)),
				new InlineCompletionItem("format()", new TextRange(0, 2)),
			],
		};

		InlineCompletionController controller = InlineCompletionControllerFactory.Create(
			textArea: editor.TextArea,
			DocumentUri,
			provider,
			configureGenerator: created => generator = created,
			handleKeys,
			options: s_options
		);

		controller.Trigger();
		DispatcherTestHelpers.PumpUntil(() => generator!.Ghost is not null);

		return (editor, window, controller, generator!);
	}

	private static void Press(TextEditor editor, Key key)
	{
#if AVALONIA
		editor.TextArea.RaiseEvent(
			new KeyEventArgs
			{
				RoutedEvent = InputElement.KeyDownEvent,
				Key = key,
				KeyModifiers = KeyModifiers.None,
			}
		);
#else
		editor.TextArea.RaiseEvent(
			new KeyEventArgs(keyboard: Keyboard.PrimaryDevice, inputSource: PresentationSource.FromVisual(editor.TextArea)!, timestamp: 0, key)
			{
				RoutedEvent = Keyboard.PreviewKeyDownEvent,
			}
		);
#endif // AVALONIA
	}

	[TestMethod]
	public void Create_DrawsTheSuggestionAsFadedTextAfterTheCaret_WithoutChangingTheText()
	{
		(TextEditor editor, HostWindow window, InlineCompletionController controller, InlineCompletionGenerator generator) = CreateShowing();

		using (window)
		using (controller)
		{
			editor.TextArea.TextView.EnsureVisualLines();

			VisualLine line = editor.TextArea.TextView.GetVisualLine(1)!;
			VisualLineElement ghost = line.Elements.Single(element => element is FormattedTextElement && element.DocumentLength == 0);

			Assert.AreEqual("r i = 1, 10 do end", generator.Ghost!.Value.Text);
			Assert.AreEqual("fo", editor.Text, "The faded text never enters the document.");
			Assert.AreEqual(2, ghost.RelativeTextOffset);
			Assert.AreEqual("fo".Length + 1, line.VisualLength, "The faded text takes one visual column of its own.");
		}
	}

	[TestMethod]
	public void Tab_InsertsTheSuggestion_AsOneUndoStep_AndPutsTheCaretAfterIt()
	{
		(TextEditor editor, HostWindow window, InlineCompletionController controller, InlineCompletionGenerator generator) = CreateShowing();

		using (window)
		using (controller)
		{
			Press(editor, Key.Tab);

			Assert.AreEqual("for i = 1, 10 do end", editor.Text);
			Assert.AreEqual(editor.Text.Length, editor.TextArea.Caret.Offset);
			Assert.IsNull(generator.Ghost);

			editor.Undo();

			Assert.AreEqual("fo", editor.Text, "One undo reverts the whole suggestion.");
		}
	}

	[TestMethod]
	public void Escape_RemovesTheSuggestion_AndLeavesTheText()
	{
		(TextEditor editor, HostWindow window, InlineCompletionController controller, InlineCompletionGenerator generator) = CreateShowing();

		using (window)
		using (controller)
		{
			Press(editor, Key.Escape);

			Assert.IsNull(generator.Ghost);
			Assert.AreEqual("fo", editor.Text);
		}
	}

	[TestMethod]
	public void TypingTheNextCharacter_ShortensTheFadedText_AndTypingAnotherCharacterRemovesIt()
	{
		(TextEditor editor, HostWindow window, InlineCompletionController controller, InlineCompletionGenerator generator) = CreateShowing();

		using (window)
		using (controller)
		{
			editor.Document.Insert(2, "r");
			editor.TextArea.Caret.Offset = 3;
			DispatcherTestHelpers.PumpUntilIdle();

			Assert.AreEqual(" i = 1, 10 do end", generator.Ghost!.Value.Text);

			editor.Document.Insert(3, "z");
			editor.TextArea.Caret.Offset = 4;
			DispatcherTestHelpers.PumpUntilIdle();

			Assert.IsNull(generator.Ghost);
		}
	}

	[TestMethod]
	public void MovingTheCaretAway_RemovesTheSuggestion()
	{
		(TextEditor editor, HostWindow window, InlineCompletionController controller, InlineCompletionGenerator generator) = CreateShowing();

		using (window)
		using (controller)
		{
			editor.TextArea.Caret.Offset = 0;
			DispatcherTestHelpers.PumpUntilIdle();

			Assert.IsNull(generator.Ghost);
		}
	}

	[TestMethod]
	public void WithoutKeyHandling_TabAndEscapeLeaveTheSuggestionToTheHost()
	{
		(TextEditor editor, HostWindow window, InlineCompletionController controller, InlineCompletionGenerator generator) = CreateShowing(
			handleKeys: false
		);

		using (window)
		using (controller)
		{
			Press(editor, Key.Tab);
			Press(editor, Key.Escape);

			Assert.IsNotNull(generator.Ghost);
			Assert.AreEqual("fo", editor.Text);
			Assert.IsTrue(controller.AcceptNextWord());
			Assert.AreEqual("for", editor.Text);
		}
	}

	[TestMethod]
	public void Dispose_RemovesTheGeneratorFromTheTextView()
	{
		(TextEditor editor, HostWindow window, InlineCompletionController controller, InlineCompletionGenerator generator) = CreateShowing();

		using (window)
		{
			controller.Dispose();

			Assert.DoesNotContain(generator, editor.TextArea.TextView.ElementGenerators);
			Assert.DoesNotContain(generator, editor.TextArea.TextView.LineTransformers);
		}
	}

	[TestMethod]
	public void Create_RejectsMissingArguments()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor("fo");

		using (window)
		{
			var provider = new ScriptedProvider();

			Assert.ThrowsExactly<ArgumentNullException>(() => InlineCompletionControllerFactory.Create(null!, DocumentUri, provider));
			Assert.ThrowsExactly<ArgumentNullException>(() => InlineCompletionControllerFactory.Create(editor.TextArea, null!, provider));
			Assert.ThrowsExactly<ArgumentNullException>(() => InlineCompletionControllerFactory.Create(editor.TextArea, DocumentUri, null!));
		}
	}

	private sealed class ScriptedProvider : IInlineCompletionProvider
	{
		internal IReadOnlyList<InlineCompletionItem>? Answer { get; set; } = [];

		public Task<IReadOnlyList<InlineCompletionItem>?> GetInlineCompletionsAsync(
			InlineCompletionRequest request,
			CancellationToken cancellationToken = default
		)
		{
			return Task.FromResult(Answer);
		}
	}
}
