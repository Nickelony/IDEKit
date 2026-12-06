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
	// The snippet that a Lua language server offers for the function keyword.
	private const string FunctionSnippet = "function ${1:name}(${2:args})\n\t$0\nend";

	[TestMethod]
	public void Complete_FunctionSnippetOnAnIndentedLine_IndentsTheContinuationLinesAndKeepsTheTabstops()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("x\n  fun");

		CommitSnippet(editor, FunctionSnippet, new TextSegment { StartOffset = 4, Length = 3 });

		Assert.AreEqual("x\n  function name(args)\n  \t\n  end", editor.Text);
		Assert.AreEqual("name", editor.SelectedText);
		Assert.AreEqual("x\n  function ".Length, editor.SelectionStart);
		Assert.IsTrue(IsInSnippetMode(editor));

		editor.TextArea.PerformTextInput("go");

		// Typing replaced the first tabstop only, and the indentation stayed.
		Assert.AreEqual("x\n  function go(args)\n  \t\n  end", editor.Text);
	}

	[TestMethod]
	public void Complete_FunctionSnippetInATabIndentedDocument_TakesTheTabsOfTheLine()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("x\n\t\tfun");

		CommitSnippet(editor, FunctionSnippet, new TextSegment { StartOffset = 4, Length = 3 });

		Assert.AreEqual("x\n\t\tfunction name(args)\n\t\t\t\n\t\tend", editor.Text);
		Assert.AreEqual("name", editor.SelectedText);
	}

	[TestMethod]
	public void Complete_FunctionSnippetInACrLfDocument_BreaksLinesWithCrLf()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("x\r\n  fun");

		CommitSnippet(editor, FunctionSnippet, new TextSegment { StartOffset = 5, Length = 3 });

		Assert.AreEqual("x\r\n  function name(args)\r\n  \t\r\n  end", editor.Text);
		Assert.AreEqual("name", editor.SelectedText);
	}

	[TestMethod]
	public void Complete_FunctionSnippetWithAnIndentationString_TurnsTheTabOfTheSnippetIntoIt()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("x\n  fun");

		editor.Options.IndentationSize = 2;
		editor.Options.ConvertTabsToSpaces = true;

		CommitSnippet(editor, FunctionSnippet, new TextSegment { StartOffset = 4, Length = 3 });

		Assert.AreEqual("x\n  function name(args)\n    \n  end", editor.Text);
		Assert.AreEqual("name", editor.SelectedText);
	}

	[TestMethod]
	public void Complete_AsIsSnippet_InsertsTheTextWithoutIndentationAndKeepsTheTabstops()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("x\n  fun");

		Commit(editor, snippetText: FunctionSnippet, mode: CompletionInsertTextMode.AsIs, segment: new TextSegment { StartOffset = 4, Length = 3 });

		Assert.AreEqual("x\n  function name(args)\n\t\nend", editor.Text);
		Assert.AreEqual("name", editor.SelectedText);
		Assert.IsTrue(IsInSnippetMode(editor));
	}

	[TestMethod]
	public void Complete_PlainMultiLineText_IndentsTheContinuationLinesAndPlacesTheCaretAfterIt()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("x\n  d");
		editor.CaretOffset = 5;

		var data = new CompletionItemAdapter(new CompletionItem("do") { InsertText = "do\n\tbody\nend" });

		data.Complete(editor.TextArea, new TextSegment { StartOffset = 4, Length = 1 }, EventArgs.Empty);

		Assert.AreEqual("x\n  do\n  \tbody\n  end", editor.Text);
		Assert.AreEqual(editor.Document.TextLength, editor.TextArea.Caret.Offset);
		Assert.IsFalse(IsInSnippetMode(editor));
	}

	[TestMethod]
	public void Complete_PlainMultiLineTextAsIs_InsertsItAsItIs()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("x\n  d");

		var data = new CompletionItemAdapter(
			new CompletionItem("do") { InsertText = "do\n\tbody\nend", InsertTextMode = CompletionInsertTextMode.AsIs }
		);

		data.Complete(editor.TextArea, new TextSegment { StartOffset = 4, Length = 1 }, EventArgs.Empty);

		Assert.AreEqual("x\n  do\n\tbody\nend", editor.Text);
	}

	[TestMethod]
	public void Complete_SnippetWithOnlyAFinalTabstop_IndentsAndPlacesTheCaretAtTheFinalTabstop()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("x\n  d");

		CommitSnippet(editor, "do\n\t$0\nend", new TextSegment { StartOffset = 4, Length = 1 });

		Assert.AreEqual("x\n  do\n  \t\n  end", editor.Text);
		Assert.AreEqual("x\n  do\n  \t".Length, editor.TextArea.Caret.Offset);
		Assert.IsFalse(IsInSnippetMode(editor));
	}

	[TestMethod]
	public void Complete_TabstopWithMultiLineDefaultText_SelectsTheIndentedText()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("x\n  f");

		CommitSnippet(editor, "f(${1:a\nb})", new TextSegment { StartOffset = 4, Length = 1 });

		// The commit indents the continuation line once, and the tabstop holds the text as planned.
		Assert.AreEqual("x\n  f(a\n  b)", editor.Text);
		Assert.AreEqual("a\n  b", editor.SelectedText);
		Assert.IsTrue(IsInSnippetMode(editor));
	}

	[TestMethod]
	public void Complete_TabstopWithATabInItsDefaultTextAndTabIndentation_KeepsTheTabstops()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("x\n  f");

		CommitSnippet(editor, "f(${1:a\tb})", new TextSegment { StartOffset = 4, Length = 1 });

		// The text goes in as the commit planned it.
		Assert.AreEqual("x\n  f(a\tb)", editor.Text);
		Assert.AreEqual("a\tb", editor.SelectedText);
		Assert.IsTrue(IsInSnippetMode(editor));
	}

	[TestMethod]
	public void Complete_TabstopWithATabInItsDefaultTextAndSpaceIndentation_KeepsTheTabAndTheTabstops()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("x\n  f");

		editor.Options.IndentationSize = 2;
		editor.Options.ConvertTabsToSpaces = true;

		CommitSnippet(editor, "f(${1:a\tb})", new TextSegment { StartOffset = 4, Length = 1 });

		// The tab is part of the default text, which the session leaves as the commit planned it, so no spaces replace it.
		Assert.AreEqual("x\n  f(a\tb)", editor.Text);
		Assert.AreEqual("a\tb", editor.SelectedText);
		Assert.IsTrue(IsInSnippetMode(editor));
	}

	[TestMethod]
	public void Complete_SnippetWithAdditionalEdits_IndentsToTheLineOfTheDocumentBeforeTheCommit()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("x\n  fun");

		var data = new CompletionItemAdapter(
			new CompletionItem("function")
			{
				InsertText = FunctionSnippet,
				InsertTextFormat = CompletionInsertTextFormat.Snippet,
				AdditionalTextEdits = [new CompletionTextEdit(new TextRange(0, 0), newText: "-- m\n")],
			}
		);

		data.Complete(editor.TextArea, new TextSegment { StartOffset = 4, Length = 3 }, EventArgs.Empty);

		Assert.AreEqual("-- m\nx\n  function name(args)\n  \t\n  end", editor.Text);
		Assert.AreEqual("name", editor.SelectedText);

		editor.Document.UndoStack.Undo();

		Assert.AreEqual("x\n  fun", editor.Text);
	}

	[TestMethod]
	public void Complete_AdjustInsertionThatReturnsRemappedPlaceholders_KeepsTheTabstops()
	{
		TextEditor editor = CompletionTestHelpers.CreateEditor("x\n  wh");

		var data = new CompletionItemAdapter(
			new CompletionItem("while") { InsertText = "while ${1:cond} do\n$0\nend", InsertTextFormat = CompletionInsertTextFormat.Snippet },

			hooks: new CompletionItemAdapterHooks
			{
				// The host indents the body one step further and remaps the tabstops to the text it returns.
				AdjustInsertion = static (_, _, insertion) => Indent(insertion, "    "),
			}
		);

		data.Complete(editor.TextArea, new TextSegment { StartOffset = 4, Length = 2 }, EventArgs.Empty);

		Assert.AreEqual("x\n  while cond do\n      \n      end", editor.Text);
		Assert.AreEqual("cond", editor.SelectedText);
		Assert.AreEqual("x\n  while ".Length, editor.SelectionStart);
		Assert.IsTrue(IsInSnippetMode(editor));

		editor.TextArea.PerformTextInput("n > 0");

		Assert.AreEqual("x\n  while n > 0 do\n      \n      end", editor.Text);
	}

	private static void Commit(TextEditor editor, string snippetText, CompletionInsertTextMode mode, TextSegment segment)
	{
		var data = new CompletionItemAdapter(
			new CompletionItem("item")
			{
				InsertText = snippetText,
				InsertTextFormat = CompletionInsertTextFormat.Snippet,
				InsertTextMode = mode,
			}
		);

		data.Complete(editor.TextArea, segment, EventArgs.Empty);
	}

	// Adds the prefix after each line break of the insertion and moves its caret and placeholders to the text that results.
	private static CompletionInsertion Indent(CompletionInsertion insertion, string prefix)
	{
		string text = insertion.Text;

		int Map(int offset) => offset + (prefix.Length * text.AsSpan(0, offset).Count('\n'));

		return new CompletionInsertion(
			text.Replace("\n", "\n" + prefix, StringComparison.Ordinal),
			insertion.CaretOffsetInText is int caret ? Map(caret) : null
		)
		{
			Placeholders =
			[
				.. insertion.Placeholders!.Select(placeholder =>
					placeholder with
					{
						Range = TextRange.FromBounds(Map(placeholder.Range.Offset), Map(placeholder.Range.EndOffset)),
					}
				),
			],
		};
	}
}
