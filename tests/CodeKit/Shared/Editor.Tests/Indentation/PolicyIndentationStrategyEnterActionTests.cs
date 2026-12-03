#if AVALONIA
using AvaloniaEdit;
using AvaloniaEdit.Document;
using Nickelony.CodeKit.Editor.Avalonia.Indentation;
using Nickelony.CodeKit.Editor.Comments;
using Nickelony.CodeKit.Editor.Indentation;
using Nickelony.CodeKit.Editor.Scanning;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.Editor.Comments;
using Nickelony.CodeKit.Editor.Indentation;
using Nickelony.CodeKit.Editor.Scanning;
using Nickelony.CodeKit.Editor.Wpf.Indentation;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

[STATestClass]
public sealed class PolicyIndentationStrategyEnterActionTests
{
	private static readonly CommentSyntax s_cLike = new("//", new BlockCommentSyntax("/*", "*/"), StringLiteralStyles.DoubleQuoted);

	private sealed class FixedEnterActionPolicy(EnterAction action) : IIndentationPolicy
	{
		public EnterAction GetEnterAction(in IndentationRequest request) => action;
	}

	private static PolicyIndentationStrategy CreateStrategy(EnterAction action) =>
		new(new TextEditorOptions { ConvertTabsToSpaces = true, IndentationSize = 4 }, new FixedEnterActionPolicy(action));

	[TestMethod]
	public void IndentLine_Indent_IndentsOneUnitFromTheLineAbove()
	{
		PolicyIndentationStrategy strategy = CreateStrategy(EnterAction.Indent);
		var document = new TextDocument("  a\r\nb");

		strategy.IndentLine(document, document.GetLineByNumber(2));

		Assert.AreEqual("  a\r\n      b", document.Text);
	}

	[TestMethod]
	public void IndentLine_Outdent_RemovesOneUnitFromTheLineAbove()
	{
		PolicyIndentationStrategy strategy = CreateStrategy(EnterAction.Outdent);
		var document = new TextDocument("        a\r\nb");

		strategy.IndentLine(document, document.GetLineByNumber(2));

		Assert.AreEqual("        a\r\n    b", document.Text);
	}

	[TestMethod]
	public void IndentLine_AppendText_FollowsTheIndentationOfTheNewLine()
	{
		PolicyIndentationStrategy strategy = CreateStrategy(new EnterAction { Kind = EnterActionKind.None, AppendText = " * " });
		var document = new TextDocument("  /**\r\nrest");

		strategy.IndentLine(document, document.GetLineByNumber(2));

		Assert.AreEqual("  /**\r\n   * rest", document.Text);
	}

	[TestMethod]
	public void IndentLine_CommentContinuation_ContinuesAStarLineInsideABlockComment()
	{
		var strategy = new PolicyIndentationStrategy(
			new TextEditorOptions { ConvertTabsToSpaces = true, IndentationSize = 4 },
			new CommentContinuationPolicy(new FixedEnterActionPolicy(EnterAction.None), s_cLike)
		);

		var document = new TextDocument("/**\r\n * text\r\nrest");

		strategy.IndentLine(document, document.GetLineByNumber(3));

		Assert.AreEqual("/**\r\n * text\r\n * rest", document.Text);
	}

	[TestMethod]
	public void IndentLine_CommentContinuation_LeavesAStarLineThatContinuesAnExpressionAlone()
	{
		var strategy = new PolicyIndentationStrategy(
			new TextEditorOptions { ConvertTabsToSpaces = true, IndentationSize = 4 },
			new CommentContinuationPolicy(new FixedEnterActionPolicy(EnterAction.None), s_cLike)
		);

		var document = new TextDocument("var x = a\r\n    * factor;\r\nrest");

		strategy.IndentLine(document, document.GetLineByNumber(3));

		Assert.AreEqual("var x = a\r\n    * factor;\r\n    rest", document.Text);
	}

	[TestMethod]
	public void IndentLine_IndentOutdent_MovesTheTextAfterTheCaretToALineAtTheIndentationAbove()
	{
		PolicyIndentationStrategy strategy = CreateStrategy(EnterAction.IndentOutdent);
		var document = new TextDocument("  do\r\nend");

		strategy.IndentLine(document, document.GetLineByNumber(2));

		Assert.AreEqual("  do\r\n      \r\n  end", document.Text);
	}

	[TestMethod]
	public void IndentLine_IndentOutdentWithAppendText_PutsTheTextOnTheIndentedLine()
	{
		PolicyIndentationStrategy strategy = CreateStrategy(new EnterAction { Kind = EnterActionKind.IndentOutdent, AppendText = "// " });
		var document = new TextDocument("{\r\n}");

		strategy.IndentLine(document, document.GetLineByNumber(2));

		Assert.AreEqual("{\r\n    // \r\n}", document.Text);
	}

	[TestMethod]
	public void IndentLine_IndentOutdent_UsesTheLineTerminatorOfTheDocument()
	{
		PolicyIndentationStrategy strategy = CreateStrategy(EnterAction.IndentOutdent);
		var document = new TextDocument("{\n}");

		strategy.IndentLine(document, document.GetLineByNumber(2));

		Assert.AreEqual("{\n    \n}", document.Text);
	}

	[TestMethod]
	public void IndentLine_IndentOutdent_KeepsTheCaretOnTheIndentedLine()
	{
		TextEditor editor = TestHost.CreateEditor("{\r\n}");
		editor.CaretOffset = 3;

		CreateStrategy(EnterAction.IndentOutdent).IndentLine(editor.Document, editor.Document.GetLineByNumber(2));

		Assert.AreEqual("{\r\n    \r\n}", editor.Document.Text);
		Assert.AreEqual(7, editor.CaretOffset);
	}

	[TestMethod]
	public void IndentLines_IndentOutdentAndAppendText_ApplyTheIndentationAlone()
	{
		PolicyIndentationStrategy strategy = CreateStrategy(new EnterAction { Kind = EnterActionKind.IndentOutdent, AppendText = "// " });
		var document = new TextDocument("  do\r\n      end");

		strategy.IndentLines(document, 2, 2);

		// The text of the line ends up on the outdented line, so it lines up with the line above.
		Assert.AreEqual("  do\r\n  end", document.Text);
	}

	[TestMethod]
	public void IndentLines_AppendText_IsNotAppended()
	{
		PolicyIndentationStrategy strategy = CreateStrategy(new EnterAction { Kind = EnterActionKind.Indent, AppendText = " * " });
		var document = new TextDocument("a\r\nb\r\nc");

		strategy.IndentLines(document, 2, 3);

		Assert.AreEqual("a\r\n    b\r\n        c", document.Text);
	}

	[TestMethod]
	public void IndentLine_LeaveUnchanged_LeavesTheTextOfTheNewLineAsItIs()
	{
		PolicyIndentationStrategy strategy = CreateStrategy(new EnterAction { Kind = EnterActionKind.LeaveUnchanged, AppendText = " * " });
		var document = new TextDocument("  [[\r\n\t rest");

		strategy.IndentLine(document, document.GetLineByNumber(2));

		Assert.AreEqual("  [[\r\n\t rest", document.Text);
	}

	[TestMethod]
	public void IndentLines_LeaveUnchanged_LeavesTheLinesAsTheyAre()
	{
		PolicyIndentationStrategy strategy = CreateStrategy(EnterAction.LeaveUnchanged);
		var document = new TextDocument("a\r\n  [[\r\n\t  text\r\n   ]]\r\nb");

		strategy.IndentLines(document, 1, 5);

		Assert.AreEqual("a\r\n  [[\r\n\t  text\r\n   ]]\r\nb", document.Text);
	}

	[TestMethod]
	public void IndentLines_PolicyThatKeepsOneLine_IndentsTheOthers()
	{
		var strategy = new PolicyIndentationStrategy(
			new TextEditorOptions { ConvertTabsToSpaces = true, IndentationSize = 4 },
			new KeepLineContainingPolicy("literal")
		);

		var document = new TextDocument("a\r\n    open literal\r\n  inside literal\r\nb");

		strategy.IndentLines(document, 1, 4);

		Assert.AreEqual("a\r\n    open literal\r\n  inside literal\r\n  b", document.Text);
	}

	private sealed class KeepLineContainingPolicy(string marker) : IIndentationPolicy
	{
		public EnterAction GetEnterAction(in IndentationRequest request) =>
			request.CurrentLineText.Contains(marker, StringComparison.Ordinal) ? EnterAction.LeaveUnchanged : EnterAction.None;
	}
}
