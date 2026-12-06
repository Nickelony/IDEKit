#if AVALONIA
using Avalonia.Input;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Commit;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows.Input;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Commit;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies the keys that step through the tabstops of a committed snippet, in an editor shown in a window.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class CompletionSnippetNavigationTests
{
	private const string CallSnippet = "rep(${1:s}, ${2:n})$0!";

	[TestMethod]
	public void Tab_AfterCommittingACallSnippet_MovesFromTheFirstParameterToTheSecond()
	{
		(TextEditor editor, HostWindow hostWindow) = CommitCallSnippet();

		using (hostWindow)
		{
			Assert.AreEqual("s", editor.SelectedText);

			CompletionInputTestHelpers.PressKey(editor, Key.Tab);

			Assert.AreEqual("rep(s, n)!", editor.Text);
			Assert.AreEqual("n", editor.SelectedText);
			Assert.AreEqual(7, editor.SelectionStart);
		}
	}

	[TestMethod]
	public void ShiftTab_OnTheSecondParameter_MovesBackToTheFirst()
	{
		(TextEditor editor, HostWindow hostWindow) = CommitCallSnippet();

		using (hostWindow)
		{
			CompletionInputTestHelpers.PressKey(editor, Key.Tab);
			CompletionInputTestHelpers.PressKey(editor, Key.Tab, shift: true);

			Assert.AreEqual("s", editor.SelectedText);
			Assert.AreEqual(4, editor.SelectionStart);
		}
	}

	[TestMethod]
	public void Tab_OnTheLastParameter_EndsTheSnippetAtTheFinalTabstop()
	{
		(TextEditor editor, HostWindow hostWindow) = CommitCallSnippet();

		using (hostWindow)
		{
			CompletionInputTestHelpers.PressKey(editor, Key.Tab);
			CompletionInputTestHelpers.PressKey(editor, Key.Tab);

			// The final tabstop stands before the exclamation mark, and the editor handles the keys again from here on.
			Assert.AreEqual("rep(s, n)!", editor.Text);
			Assert.AreEqual(0, editor.SelectionLength);
			Assert.AreEqual("rep(s, n)".Length, editor.TextArea.Caret.Offset);
			Assert.IsFalse(IsInSnippetMode(editor));
		}
	}

	[TestMethod]
	public void ShiftTab_OnTheFirstParameter_StaysOnIt()
	{
		(TextEditor editor, HostWindow hostWindow) = CommitCallSnippet();

		using (hostWindow)
		{
			CompletionInputTestHelpers.PressKey(editor, Key.Tab, shift: true);

			Assert.AreEqual("s", editor.SelectedText);
			Assert.IsTrue(IsInSnippetMode(editor));
		}
	}

	[TestMethod]
	public void Tab_InSnippetMode_InsertsNoTabCharacter()
	{
		(TextEditor editor, HostWindow hostWindow) = CommitCallSnippet();

		using (hostWindow)
		{
			CompletionInputTestHelpers.PressKey(editor, Key.Tab);
			Assert.AreEqual("rep(s, n)!", editor.Text);
		}
	}

	[TestMethod]
	public void TypingOverEachParameter_ReplacesItAndKeepsTheNextOneInPlace()
	{
		(TextEditor editor, HostWindow hostWindow) = CommitCallSnippet();

		using (hostWindow)
		{
			editor.TextArea.PerformTextInput("str");
			CompletionInputTestHelpers.PressKey(editor, Key.Tab);

			Assert.AreEqual("n", editor.SelectedText);

			editor.TextArea.PerformTextInput("3");

			Assert.AreEqual("rep(str, 3)!", editor.Text);
		}
	}

	[TestMethod]
	public void Enter_InSnippetMode_LeavesSnippetModeWithTheCaretAtTheFinalTabstop()
	{
		(TextEditor editor, HostWindow hostWindow) = CommitCallSnippet();

		using (hostWindow)
		{
			CompletionInputTestHelpers.PressKey(editor, Key.Return);

			// The key ended the snippet instead of inserting a line terminator, and the caret is where the $0 stands, before the exclamation mark.
			Assert.AreEqual("rep(s, n)!", editor.Text);
			Assert.AreEqual("rep(s, n)".Length, editor.TextArea.Caret.Offset);
			Assert.IsFalse(IsInSnippetMode(editor));
		}
	}

	[TestMethod]
	public void Enter_InSnippetModeWithoutAFinalTabstop_LeavesTheCaretAtTheEndOfTheInsertedText()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("re!");

		using (hostWindow)
		{
			var data = new CompletionItemAdapter(
				new CompletionItem("rep") { InsertText = "rep(${1:s}, ${2:n})", InsertTextFormat = CompletionInsertTextFormat.Snippet }
			);

			data.Complete(editor.TextArea, new TextSegment { StartOffset = 0, Length = 2 }, EventArgs.Empty);

			CompletionInputTestHelpers.PressKey(editor, Key.Tab);
			CompletionInputTestHelpers.PressKey(editor, Key.Return);

			Assert.AreEqual("rep(s, n)!", editor.Text);
			Assert.AreEqual("rep(s, n)".Length, editor.TextArea.Caret.Offset);
			Assert.IsFalse(IsInSnippetMode(editor));
		}
	}

	[TestMethod]
	public void Escape_InSnippetMode_LeavesSnippetModeWithTheCaretWhereItIs()
	{
		(TextEditor editor, HostWindow hostWindow) = CommitCallSnippet();

		using (hostWindow)
		{
			CompletionInputTestHelpers.PressKey(editor, Key.Tab);
			CompletionInputTestHelpers.PressKey(editor, Key.Escape);

			Assert.AreEqual("rep(s, n)!", editor.Text);
			Assert.AreEqual("rep(s, n".Length, editor.TextArea.Caret.Offset);
			Assert.IsFalse(IsInSnippetMode(editor));
		}
	}

	[TestMethod]
	public void Tab_AfterLeavingSnippetMode_NoLongerSelectsAParameter()
	{
		(TextEditor editor, HostWindow hostWindow) = CommitCallSnippet();

		using (hostWindow)
		{
			CompletionInputTestHelpers.PressKey(editor, Key.Escape);
			editor.TextArea.ClearSelection();

			CompletionInputTestHelpers.PressKey(editor, Key.Tab);

			Assert.AreEqual(string.Empty, editor.SelectedText);
		}
	}

	[TestMethod]
	public void Tab_ConsumedByTheHostWindowBeforeTheEditor_DoesNotReachTheSnippet()
	{
		(TextEditor editor, HostWindow hostWindow) = CommitCallSnippet();

		using (hostWindow)
		{
			CompletionInputTestHelpers.ConsumeKeyAboveEditor(hostWindow, Key.Tab);

			CompletionInputTestHelpers.PressKey(editor, Key.Tab);

			// A key binding that handles Tab above the text area runs first, in snippet mode too, so the first parameter stays selected.
			Assert.AreEqual("s", editor.SelectedText);
		}
	}

	[TestMethod]
	public void Tab_AfterTheDocumentWasSwapped_ThrowsNothingAndLeavesSnippetMode()
	{
		(TextEditor editor, HostWindow hostWindow) = CommitCallSnippet();

		using (hostWindow)
		{
			editor.Document = new TextDocument("ab");

			CompletionInputTestHelpers.PressKey(editor, Key.Tab);

			Assert.IsFalse(IsInSnippetMode(editor));
			Assert.AreEqual(string.Empty, editor.SelectedText);
		}
	}

	[TestMethod]
	public void Enter_AfterTheCaretLeftTheSnippet_IsLeftToTheEditor()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("re\nnext");

		using (hostWindow)
		{
			Commit(editor, snippetText: "rep(${1:s}, ${2:n})", offset: 0, length: 2);
			editor.TextArea.ClearSelection();
			editor.TextArea.Caret.Offset = editor.Document.TextLength;

			CompletionInputTestHelpers.PressKey(editor, Key.Return);

			// The key went to the editor, so the caret did not jump to where the snippet's final tabstop stands.
			Assert.AreEqual("rep(s, n)\nnext", editor.Text);
			Assert.AreEqual(editor.Document.TextLength, editor.TextArea.Caret.Offset);
			Assert.IsFalse(IsInSnippetMode(editor));
		}
	}

	[TestMethod]
	public void Tab_AfterTheCaretLeftTheSnippet_IsLeftToTheEditor()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("re\nnext");

		using (hostWindow)
		{
			Commit(editor, snippetText: "rep(${1:s}, ${2:n})", offset: 0, length: 2);
			editor.TextArea.ClearSelection();
			editor.TextArea.Caret.Offset = editor.Document.TextLength;

			CompletionInputTestHelpers.PressKey(editor, Key.Tab);

			Assert.AreEqual(string.Empty, editor.SelectedText);
			Assert.IsFalse(IsInSnippetMode(editor));
		}
	}

	[TestMethod]
	public void Enter_AfterTypingAKeyAtATimeIntoTheTabstopThatEndsTheSnippet_LandsAfterTheTypedText()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("lo");

		using (hostWindow)
		{
			Commit(editor, snippetText: "local ${1:name}", offset: 0, length: 2);

			foreach (char character in "abc")
				editor.TextArea.PerformTextInput(character.ToString());

			CompletionInputTestHelpers.PressKey(editor, Key.Return);

			Assert.AreEqual("local abc", editor.Text);
			Assert.AreEqual("local abc".Length, editor.TextArea.Caret.Offset);
			Assert.IsFalse(IsInSnippetMode(editor));
		}
	}

	[TestMethod]
	public void Enter_AfterTypingAKeyAtATimeIntoTheTabstopThatTheFinalTabstopFollows_LandsAfterTheTypedText()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("f");

		using (hostWindow)
		{
			Commit(editor, snippetText: "f(${1:x}$0)", offset: 0, length: 1);

			foreach (char character in "ab")
				editor.TextArea.PerformTextInput(character.ToString());

			CompletionInputTestHelpers.PressKey(editor, Key.Return);

			Assert.AreEqual("f(ab)", editor.Text);
			Assert.AreEqual("f(ab".Length, editor.TextArea.Caret.Offset);
		}
	}

	[TestMethod]
	public void Enter_AfterTypingIntoATabstopWhoseMirrorEndsTheSnippet_LandsAfterTheMirror()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("lo");

		using (hostWindow)
		{
			Commit(editor, snippetText: "local ${1:x} = $1", offset: 0, length: 2);

			foreach (char character in "ab")
				editor.TextArea.PerformTextInput(character.ToString());

			CompletionInputTestHelpers.PressKey(editor, Key.Return);

			Assert.AreEqual("local ab = ab", editor.Text);
			Assert.AreEqual("local ab = ab".Length, editor.TextArea.Caret.Offset);
		}
	}

	[TestMethod]
	public void Tab_AfterASnippetCommittedInsideAnother_VisitsOnlyTheInnerTabstops()
	{
		(TextEditor editor, HostWindow hostWindow) = CommitCallSnippet();

		using (hostWindow)
		{
			Commit(editor, snippetText: "f(${1:a})", offset: editor.SelectionStart, length: editor.SelectionLength);

			CompletionInputTestHelpers.PressKey(editor, Key.Tab);

			// The outer snippet ended when the inner one began, so Tab leaves the inner one at its final tabstop and never reaches the second parameter.
			Assert.AreEqual("rep(f(a), n)!", editor.Text);
			Assert.AreEqual(0, editor.SelectionLength);
			Assert.AreEqual("rep(f(a)".Length, editor.TextArea.Caret.Offset);
			Assert.IsFalse(IsInSnippetMode(editor));
		}
	}

	[TestMethod]
	public void Tab_AfterCommittingAMultiLineFunctionSnippetOnAnIndentedLine_StepsFromTheNameToTheArgumentsAndEnterLandsOnTheIndentedBody()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("x\n  fun");

		using (hostWindow)
		{
			Commit(editor, snippetText: "function ${1:name}(${2:args})\n\t$0\nend", offset: 4, length: 3);

			const string committed = "x\n  function name(args)\n  \t\n  end";

			Assert.AreEqual(committed, editor.Text);
			Assert.AreEqual("name", editor.SelectedText);

			CompletionInputTestHelpers.PressKey(editor, Key.Tab);

			Assert.AreEqual(committed, editor.Text);
			Assert.AreEqual("args", editor.SelectedText);

			CompletionInputTestHelpers.PressKey(editor, Key.Return);

			// The final tabstop stands on the body line after the indentation of the line and the tab of the snippet.
			Assert.AreEqual("x\n  function name(args)\n  \t".Length, editor.TextArea.Caret.Offset);
			Assert.IsFalse(IsInSnippetMode(editor));
		}
	}

	[TestMethod]
	public void Tab_AfterCommittingNestedTabstops_VisitsTheOuterOneThenTheInnerOneThenTheFinalTabstop()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("f");

		using (hostWindow)
		{
			Commit(editor, snippetText: "f(${1:foo ${2:bar}})$0;", offset: 0, length: 1);

			Assert.AreEqual("f(foo bar);", editor.Text);
			Assert.AreEqual("foo bar", editor.SelectedText);

			CompletionInputTestHelpers.PressKey(editor, Key.Tab);

			Assert.AreEqual("bar", editor.SelectedText);

			editor.TextArea.PerformTextInput("baz");
			CompletionInputTestHelpers.PressKey(editor, Key.Tab);

			Assert.AreEqual("f(foo baz);", editor.Text);
			Assert.AreEqual("f(foo baz)".Length, editor.TextArea.Caret.Offset);
			Assert.IsFalse(IsInSnippetMode(editor));
		}
	}

	[TestMethod]
	public void TypingOverTheOuterOfNestedTabstops_DropsTheInnerOneFromTheTabOrder()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("f");

		using (hostWindow)
		{
			Commit(editor, snippetText: "f(${1:foo ${2:bar}}, ${3:c})", offset: 0, length: 1);

			editor.TextArea.PerformTextInput("x");
			CompletionInputTestHelpers.PressKey(editor, Key.Tab);

			Assert.AreEqual("f(x, c)", editor.Text);
			Assert.AreEqual("c", editor.SelectedText);
		}
	}

	[TestMethod]
	public void TypingInANestedTabstop_UpdatesTheMirrorOfTheOuterTabstop()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("x");

		using (hostWindow)
		{
			Commit(editor, snippetText: "${1:foo ${2:bar}} = $1", offset: 0, length: 1);

			Assert.AreEqual("foo bar = foo bar", editor.Text);

			CompletionInputTestHelpers.PressKey(editor, Key.Tab);
			editor.TextArea.PerformTextInput("q");

			Assert.AreEqual("foo q = foo q", editor.Text);
		}
	}

	[TestMethod]
	public void Tab_AfterCommittingTouchingTabstops_StepsFromTheFirstToTheSecondWithoutTypedTextCrossing()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("x");

		using (hostWindow)
		{
			Commit(editor, snippetText: "${1:name}${2:args}", offset: 0, length: 1);

			editor.TextArea.PerformTextInput("n");
			CompletionInputTestHelpers.PressKey(editor, Key.Tab);

			Assert.AreEqual("nargs", editor.Text);
			Assert.AreEqual("args", editor.SelectedText);
			Assert.AreEqual(1, editor.SelectionStart);

			editor.TextArea.PerformTextInput("a");

			Assert.AreEqual("na", editor.Text);
		}
	}

	[TestMethod]
	public void Tab_AfterCommittingAMultiLineDefaultText_ReachesTheNextTabstop()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("x\n  f");

		using (hostWindow)
		{
			Commit(editor, snippetText: "f(${1:a\nb}, ${2:c})", offset: 4, length: 1);

			Assert.AreEqual("x\n  f(a\n  b, c)", editor.Text);
			Assert.AreEqual("a\n  b", editor.SelectedText);

			CompletionInputTestHelpers.PressKey(editor, Key.Tab);

			Assert.AreEqual("c", editor.SelectedText);
		}
	}

	[TestMethod]
	public void Tab_AfterTheCaretWasMovedIntoAnotherTabstop_ContinuesFromThatTabstop()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("x");

		using (hostWindow)
		{
			Commit(editor, snippetText: "${1:a} ${2:b} ${3:c}", offset: 0, length: 1);

			editor.TextArea.ClearSelection();
			editor.TextArea.Caret.Offset = 3;

			CompletionInputTestHelpers.PressKey(editor, Key.Tab);

			Assert.AreEqual("c", editor.SelectedText);
		}
	}

	[TestMethod]
	public void Undo_AfterCommittingASnippet_RemovesItInOneStepAndLeavesSnippetMode()
	{
		(TextEditor editor, HostWindow hostWindow) = CommitCallSnippet();

		using (hostWindow)
		{
			editor.Document.UndoStack.Undo();

			Assert.AreEqual("re", editor.Text);
			Assert.IsFalse(editor.Document.UndoStack.CanUndo);
			Assert.IsFalse(IsInSnippetMode(editor));
		}
	}

	[TestMethod]
	public void Undo_AfterTypingIntoAMirroredTabstop_RestoresTheTabstopAndItsMirrorInOneStep()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("lo");

		using (hostWindow)
		{
			Commit(editor, snippetText: "local ${1:x} = $1", offset: 0, length: 2);

			editor.TextArea.PerformTextInput("count");

			Assert.AreEqual("local count = count", editor.Text);

			editor.Document.UndoStack.Undo();

			Assert.AreEqual("local x = x", editor.Text);
		}
	}

	[TestMethod]
	public void Tab_AfterACommitByATypedCharacter_StartsFromTheFirstTabstopAndTheCharacterJoinsTheFinalTabstop()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("re");

		using (hostWindow)
		{
			var data = new CompletionItemAdapter(
				new CompletionItem("rep") { InsertText = CallSnippet, InsertTextFormat = CompletionInsertTextFormat.Snippet }
			);

			data.Complete(editor.TextArea, new TextSegment { StartOffset = 0, Length = 2 }, TypedCharacter(editor, "("));

			// The caret stands at the final tabstop, where the typed character lands, and no tabstop is selected for it to overwrite.
			Assert.AreEqual("rep(s, n)!", editor.Text);
			Assert.AreEqual(0, editor.SelectionLength);
			Assert.AreEqual("rep(s, n)".Length, editor.TextArea.Caret.Offset);
			Assert.IsTrue(IsInSnippetMode(editor));

			editor.TextArea.PerformTextInput(";");

			Assert.AreEqual("rep(s, n);!", editor.Text);
			Assert.IsTrue(IsInSnippetMode(editor));

			CompletionInputTestHelpers.PressKey(editor, Key.Tab);

			Assert.AreEqual("s", editor.SelectedText);
		}
	}

	[TestMethod]
	public void Tab_AfterAnInsertionThatWasRewrittenWithoutPlaceholders_StepsThroughTheTabstopsOfTheRewrite()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("re");

		using (hostWindow)
		{
			var data = new CompletionItemAdapter(
				new CompletionItem("rep") { InsertText = "rep(${1:s}, ${2:n})", InsertTextFormat = CompletionInsertTextFormat.Snippet },

				hooks: new CompletionItemAdapterHooks
				{
					AdjustInsertion = static (_, _, insertion) => new CompletionInsertion("string." + insertion.Text, null),
				}
			);

			data.Complete(editor.TextArea, new TextSegment { StartOffset = 0, Length = 2 }, EventArgs.Empty);

			Assert.AreEqual("string.rep(s, n)", editor.Text);
			Assert.AreEqual("s", editor.SelectedText);

			CompletionInputTestHelpers.PressKey(editor, Key.Tab);

			Assert.AreEqual("n", editor.SelectedText);
		}
	}

	private static void Commit(TextEditor editor, string snippetText, int offset, int length)
	{
		new CompletionItemAdapter(
			new CompletionItem("item") { InsertText = snippetText, InsertTextFormat = CompletionInsertTextFormat.Snippet }
		).Complete(editor.TextArea, new TextSegment { StartOffset = offset, Length = length }, EventArgs.Empty);
	}

	private static (TextEditor Editor, HostWindow HostWindow) CommitCallSnippet()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("re");

		var data = new CompletionItemAdapter(
			new CompletionItem("rep") { InsertText = CallSnippet, InsertTextFormat = CompletionInsertTextFormat.Snippet }
		);

		data.Complete(editor.TextArea, new TextSegment { StartOffset = 0, Length = 2 }, EventArgs.Empty);

		Assert.IsTrue(IsInSnippetMode(editor));

		return (editor, hostWindow);
	}

	private static bool IsInSnippetMode(TextEditor editor) => !editor.TextArea.StackedInputHandlers.IsEmpty;

	private static EventArgs TypedCharacter(TextEditor editor, string text)
	{
#if AVALONIA
		return new TextInputEventArgs { Text = text };
#else
		return new TextCompositionEventArgs(Keyboard.PrimaryDevice, new TextComposition(InputManager.Current, editor.TextArea, text));
#endif // AVALONIA
	}
}
