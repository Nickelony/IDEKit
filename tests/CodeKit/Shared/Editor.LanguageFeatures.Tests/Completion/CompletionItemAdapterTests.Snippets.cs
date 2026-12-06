#if AVALONIA
using AvaloniaEdit;
using AvaloniaEdit.Document;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Commit;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Snippets;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Commit;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Snippets;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

public sealed partial class CompletionItemAdapterTests
{
	private const string CallSnippet = "rep(${1:s}, ${2:n})$0";

	[TestMethod]
	public void Complete_SnippetWithTabstops_InsertsTheExpandedTextAndSelectsTheFirstTabstop()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("re");

		CommitSnippet(editor, CallSnippet, new TextSegment { StartOffset = 0, Length = 2 });

		Assert.AreEqual("rep(s, n)", editor.Text);
		Assert.AreEqual("s", editor.SelectedText);
		Assert.AreEqual(4, editor.SelectionStart);
		Assert.AreEqual(5, editor.TextArea.Caret.Offset);
		Assert.IsTrue(IsInSnippetMode(editor));
	}

	[TestMethod]
	public void Complete_SnippetWithNestedTabstops_SelectsTheOuterTabstopAndKeepsTheInnerOne()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("f");

		CommitSnippet(editor, "f(${1:foo ${2:bar}})", new TextSegment { StartOffset = 0, Length = 1 });

		Assert.AreEqual("f(foo bar)", editor.Text);
		Assert.AreEqual("foo bar", editor.SelectedText);
		Assert.IsTrue(IsInSnippetMode(editor));
	}

	[TestMethod]
	public void Complete_SnippetWithAdditionalEdits_IsOneUndoUnitThatLeavesSnippetMode()
	{
		const string text = "xx re yy";
		TextEditor editor = CompletionTestHelpers.CreateEditor(text);

		var data = new CompletionItemAdapter(
			new CompletionItem("rep")
			{
				InsertText = CallSnippet,
				InsertTextFormat = CompletionInsertTextFormat.Snippet,

				AdditionalTextEdits =
				[
					new CompletionTextEdit(new TextRange(0, 0), newText: "//"),
					new CompletionTextEdit(new TextRange(text.Length, 0), newText: "!"),
				],
			}
		);

		data.Complete(editor.TextArea, new TextSegment { StartOffset = 3, Length = 2 }, EventArgs.Empty);

		// The edit above the snippet moved it, and the first tabstop is still the selection.
		Assert.AreEqual("//xx rep(s, n) yy!", editor.Text);
		Assert.AreEqual("s", editor.SelectedText);
		Assert.AreEqual("//xx rep(".Length, editor.SelectionStart);
		Assert.IsTrue(IsInSnippetMode(editor));

		// The snippet and both additional edits were one change, so a single undo restores the document.
		editor.Document.UndoStack.Undo();

		Assert.AreEqual(text, editor.Text);
		Assert.IsFalse(editor.Document.UndoStack.CanUndo);
		Assert.IsFalse(IsInSnippetMode(editor));
	}

	[TestMethod]
	public void Complete_DeclinedSnippetCommit_InsertsNothingAndStaysOutOfSnippetMode()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("re");

		var data = new CompletionItemAdapter(
			new CompletionItem("rep") { InsertText = CallSnippet, InsertTextFormat = CompletionInsertTextFormat.Snippet },
			hooks: new CompletionItemAdapterHooks { CanCommit = static _ => false }
		);

		data.Complete(editor.TextArea, new TextSegment { StartOffset = 0, Length = 2 }, EventArgs.Empty);

		Assert.AreEqual("re", editor.Text);
		Assert.IsFalse(editor.Document.UndoStack.CanUndo);
		Assert.IsFalse(IsInSnippetMode(editor));
	}

	[TestMethod]
	public void Complete_AdjustInsertionOnASnippet_ReceivesTheExpandedTextAtTheItemRangeAndKeepsTheTabstopsWhenTheTextIsUnchanged()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("obj:re");
		int replacementOffset = -1;
		CompletionInsertion received = default;

		var data = new CompletionItemAdapter(
			new CompletionItem("rep")
			{
				TextEdit = new CompletionTextEdit(new TextRange(3, 3), newText: ":rep(${1:s}, ${2:n})$0"),
				InsertTextFormat = CompletionInsertTextFormat.Snippet,
			},

			hooks: new CompletionItemAdapterHooks
			{
				AdjustInsertion = (_, offset, insertion) =>
				{
					replacementOffset = offset;
					received = insertion;

					return insertion;
				},
			}
		);

		// The popup segment covers the typed word only, and the item's edit range starts at the separator before it.
		data.Complete(editor.TextArea, new TextSegment { StartOffset = 4, Length = 2 }, EventArgs.Empty);

		Assert.AreEqual(3, replacementOffset);
		Assert.AreEqual(":rep(s, n)", received.Text);
		Assert.AreEqual(":rep(s, n)".Length, received.CaretOffsetInText);
		Assert.IsNotNull(received.Placeholders);
		Assert.AreEqual("obj:rep(s, n)", editor.Text);
		Assert.AreEqual("s", editor.SelectedText);
		Assert.IsTrue(IsInSnippetMode(editor));
	}

	[TestMethod]
	public void Complete_AdjustInsertionThatChangesTheSnippetText_KeepsTheTabstopsAndLeavesTheSelectionToTheSnippet()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("re");

		var data = new CompletionItemAdapter(
			new CompletionItem("rep") { InsertText = CallSnippet, InsertTextFormat = CompletionInsertTextFormat.Snippet },

			hooks: new CompletionItemAdapterHooks
			{
				AdjustInsertion = static (_, _, insertion) => new CompletionInsertion(insertion.Text + ";", CaretOffsetInText: 4),
			}
		);

		data.Complete(editor.TextArea, new TextSegment { StartOffset = 0, Length = 2 }, EventArgs.Empty);

		// The tabstops follow the rewrite, and the caret that the hook named applies to a plain insertion only.
		Assert.AreEqual("rep(s, n);", editor.Text);
		Assert.AreEqual("s", editor.SelectedText);
		Assert.AreEqual(4, editor.SelectionStart);
		Assert.IsTrue(IsInSnippetMode(editor));
	}

	[TestMethod]
	public void Complete_SnippetWithARepeatedTabstop_MirrorsTheFirstOccurrenceWhileItIsEdited()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("lo");

		CommitSnippet(editor, "local ${1:x} = $1", new TextSegment { StartOffset = 0, Length = 2 });

		Assert.AreEqual("local x = x", editor.Text);
		Assert.AreEqual("x", editor.SelectedText);

		editor.TextArea.PerformTextInput("count");

		Assert.AreEqual("local count = count", editor.Text);
	}

	[TestMethod]
	public void Complete_MultiLineSnippet_IndentsTheContinuationLinesLikeTheEditorSnippet()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("x\n  wh");

		editor.Options.IndentationSize = 2;
		editor.Options.ConvertTabsToSpaces = true;

		CommitSnippet(editor, "while ${1:cond} do\n\t$0\nend", new TextSegment { StartOffset = 4, Length = 2 });

		// The editor's snippet inserts the line terminators and tabs itself: each continuation line takes the indentation of the line
		// the snippet lands on, and a tab becomes the editor's indentation string.
		Assert.AreEqual("x\n  while cond do\n    \n  end", editor.Text);
		Assert.AreEqual("cond", editor.SelectedText);
	}

	[TestMethod]
	public void Complete_MultiLineSnippetInADocumentWithoutLineBreaks_BreaksLinesWithThePlatformLineTerminator()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("wh");

		CommitSnippet(editor, "while ${1:cond} do\n$0\nend", new TextSegment { StartOffset = 0, Length = 2 });

		// The editor's snippet reads the line terminator from the document, and falls back to the platform's when the document has none.
		Assert.AreEqual($"while cond do{Environment.NewLine}{Environment.NewLine}end", editor.Text);
	}

	[TestMethod]
	public void Complete_DocumentSwappedInSnippetMode_LeavesSnippetMode()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("re");

		CommitSnippet(editor, CallSnippet, new TextSegment { StartOffset = 0, Length = 2 });
		Assert.IsTrue(IsInSnippetMode(editor));

		editor.Document = new TextDocument("ab");

		Assert.IsFalse(IsInSnippetMode(editor));
	}

	[TestMethod]
	public void Complete_CaretMovedOutOfTheInsertedText_LeavesSnippetMode()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("re\nnext");

		CommitSnippet(editor, CallSnippet, new TextSegment { StartOffset = 0, Length = 2 });
		editor.TextArea.ClearSelection();
		editor.TextArea.Caret.Offset = editor.Document.TextLength;

		Assert.IsFalse(IsInSnippetMode(editor));
	}

	[TestMethod]
	public void Complete_CaretMovedBeforeTheInsertedText_LeavesSnippetMode()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("xx re");

		CommitSnippet(editor, CallSnippet, new TextSegment { StartOffset = 3, Length = 2 });
		editor.TextArea.ClearSelection();
		editor.TextArea.Caret.Offset = 1;

		Assert.IsFalse(IsInSnippetMode(editor));
	}

	[TestMethod]
	public void Complete_CaretMovedWithinTheInsertedText_StaysInSnippetMode()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("re\nnext");

		CommitSnippet(editor, CallSnippet, new TextSegment { StartOffset = 0, Length = 2 });
		editor.TextArea.ClearSelection();
		editor.TextArea.Caret.Offset = "rep(s, n".Length;

		Assert.IsTrue(IsInSnippetMode(editor));

		editor.TextArea.Caret.Offset = "rep(s, n)".Length;

		// The end of the inserted text still belongs to the snippet.
		Assert.IsTrue(IsInSnippetMode(editor));
	}

	[TestMethod]
	public void Complete_SnippetInsideAnActiveSnippet_ReplacesItAndLeavesOneSnippetMode()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("re");

		CommitSnippet(editor, CallSnippet, new TextSegment { StartOffset = 0, Length = 2 });
		CommitSnippet(editor, "f(${1:a})", new TextSegment { StartOffset = editor.SelectionStart, Length = editor.SelectionLength });

		Assert.AreEqual("rep(f(a), n)", editor.Text);
		Assert.AreEqual("a", editor.SelectedText);
		Assert.AreEqual(1, editor.TextArea.StackedInputHandlers.Count());
	}

	[TestMethod]
	public void Complete_SnippetWithTouchingTabstops_SelectsTheFirstOneAndLeavesTheSecondOutsideTheTypedText()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("x");

		CommitSnippet(editor, "${1:name}${2:args}", new TextSegment { StartOffset = 0, Length = 1 });

		Assert.AreEqual("nameargs", editor.Text);
		Assert.AreEqual("name", editor.SelectedText);
		Assert.IsTrue(IsInSnippetMode(editor));

		editor.TextArea.PerformTextInput("n");

		Assert.AreEqual("nargs", editor.Text);
		Assert.AreEqual(1, editor.TextArea.Caret.Offset);
	}

	[TestMethod]
	public void Complete_TabstopRepeatedBeforeItsDefault_ShowsTheDefaultAtEveryOccurrence()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("x");

		CommitSnippet(editor, "$1 = ${1:value}", new TextSegment { StartOffset = 0, Length = 1 });

		Assert.AreEqual("value = value", editor.Text);
		Assert.AreEqual("value", editor.SelectedText);
		Assert.AreEqual(0, editor.SelectionStart);

		editor.TextArea.PerformTextInput("n");

		Assert.AreEqual("n = n", editor.Text);
	}

	[TestMethod]
	public void Complete_InsertionAtTheSnippetStart_StaysOutOfTheFirstTabstop()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("re");

		var data = new CompletionItemAdapter(
			new CompletionItem("rep")
			{
				InsertText = "${1:name} = 1",
				InsertTextFormat = CompletionInsertTextFormat.Snippet,
				AdditionalTextEdits = [new CompletionTextEdit(new TextRange(0, 0), newText: "local ")],
			}
		);

		data.Complete(editor.TextArea, new TextSegment { StartOffset = 0, Length = 2 }, EventArgs.Empty);

		Assert.AreEqual("local name = 1", editor.Text);
		Assert.AreEqual("name", editor.SelectedText);
		Assert.AreEqual("local ".Length, editor.SelectionStart);

		editor.TextArea.PerformTextInput("abc");

		// The tabstop was only `name`, so typing replaced it and nothing else.
		Assert.AreEqual("local abc = 1", editor.Text);
	}

	[TestMethod]
	public void Complete_ExpandSnippetHook_InsertsWhatTheHostFunctionReturns()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("re");

		var data = new CompletionItemAdapter(
			new CompletionItem("rep") { InsertText = "rep<name>", InsertTextFormat = CompletionInsertTextFormat.Snippet },
			hooks: new CompletionItemAdapterHooks { ExpandSnippet = new AngleBracketExpander().Expand }
		);

		data.Complete(editor.TextArea, new TextSegment { StartOffset = 0, Length = 2 }, EventArgs.Empty);

		// The host dialect writes a placeholder as <name>, and the LSP dialect would have left the text as it is.
		Assert.AreEqual("repname", editor.Text);
		Assert.AreEqual("name", editor.SelectedText);
	}

	private sealed class AngleBracketExpander : ISnippetExpander
	{
		public SnippetExpansion Expand(string snippet)
		{
			int open = snippet.IndexOf('<');
			int close = snippet.IndexOf('>');

			string name = snippet[(open + 1)..close];

			return new SnippetExpansion(
				snippet[..open] + name + snippet[(close + 1)..],
				[new SnippetPlaceholder(Index: 1, new TextRange(open, name.Length), Choices: null)]
			);
		}
	}

	private static void CommitSnippet(TextEditor editor, string snippetText, TextSegment segment)
	{
		var data = new CompletionItemAdapter(
			new CompletionItem("item") { InsertText = snippetText, InsertTextFormat = CompletionInsertTextFormat.Snippet }
		);

		data.Complete(editor.TextArea, segment, EventArgs.Empty);
	}

	private static bool IsInSnippetMode(TextEditor editor) => !editor.TextArea.StackedInputHandlers.IsEmpty;
}
