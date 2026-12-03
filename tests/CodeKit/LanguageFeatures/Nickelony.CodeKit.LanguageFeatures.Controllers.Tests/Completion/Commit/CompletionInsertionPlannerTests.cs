using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Commit;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Snippets;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

/// <summary>
/// Verifies how a multi-line insertion takes the indentation and the line terminators of the line
/// it lands on, and that its caret and tabstops follow the text they described, without an editor.
/// </summary>
[TestClass]
public sealed class CompletionInsertionPlannerTests
{
	private const string FunctionSnippet = "function ${1:name}(${2:args})\n\t$0\nend";

	[TestMethod]
	public void Plan_NullSnapshot_ThrowsArgumentNullException()
	{
		var request = new CompletionInsertionPlanRequest(
			Snapshot: null!,
			ReplacementOffset: 0,
			Insertion: new CompletionInsertion("a", CaretOffsetInText: null),
			Mode: CompletionInsertTextMode.AdjustIndentation
		);

		Assert.ThrowsExactly<ArgumentNullException>(() => CompletionInsertionPlanner.Plan(request));
	}

	[TestMethod]
	public void Plan_DefaultInsertion_ThrowsArgumentNullException()
	{
		var request = new CompletionInsertionPlanRequest(
			Snapshot: new StringTextSnapshot(""),
			ReplacementOffset: 0,
			Insertion: default,
			Mode: CompletionInsertTextMode.AdjustIndentation
		);

		Assert.ThrowsExactly<ArgumentNullException>(() => CompletionInsertionPlanner.Plan(request));
	}

	[TestMethod]
	public void Plan_OffsetOutsideTheSnapshot_ThrowsArgumentOutOfRangeException()
	{
		var request = new CompletionInsertionPlanRequest(
			Snapshot: new StringTextSnapshot("ab"),
			ReplacementOffset: 3,
			Insertion: new CompletionInsertion("a", CaretOffsetInText: null),
			Mode: CompletionInsertTextMode.AdjustIndentation
		);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CompletionInsertionPlanner.Plan(request));
	}

	[TestMethod]
	public void Plan_UndefinedMode_ThrowsArgumentOutOfRangeException()
	{
		var request = new CompletionInsertionPlanRequest(
			Snapshot: new StringTextSnapshot("ab"),
			ReplacementOffset: 0,
			Insertion: new CompletionInsertion("a", CaretOffsetInText: null),
			Mode: (CompletionInsertTextMode)9
		);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CompletionInsertionPlanner.Plan(request));
	}

	[TestMethod]
	public void Plan_SingleLineText_IsReturnedAsItIs()
	{
		CompletionInsertion insertion = Resolve("rep(${1:s}, ${2:n})$0");

		CompletionInsertion planned = PlanOnLine(line: "  re", column: 2, insertion);

		Assert.AreEqual(insertion, planned);
		Assert.AreSame(insertion.Placeholders, planned.Placeholders);
	}

	[TestMethod]
	public void Plan_AdjustIndentation_PrefixesEachContinuationLineWithTheIndentationOfTheLine()
	{
		CompletionInsertion planned = PlanOnLine(line: "  wh", column: 2, insertion: Resolve("while ${1:cond} do\n\tbody\nend"));
		Assert.AreEqual("while cond do\n  \tbody\n  end", planned.Text);
	}

	[TestMethod]
	public void Plan_AdjustIndentation_UsesTheTabsOfALineThatIsIndentedWithTabs()
	{
		CompletionInsertion planned = PlanOnLine(line: "\t\tfun", column: 2, insertion: Resolve("do\nend"));
		Assert.AreEqual("do\n\t\tend", planned.Text);
	}

	[TestMethod]
	public void Plan_AdjustIndentation_TakesOnlyTheWhitespaceBeforeTheReplacementOffset()
	{
		// The offset lies inside the leading whitespace, so only the two spaces before it count.
		CompletionInsertion planned = PlanOnLine(line: "    x", column: 2, insertion: Resolve("do\nend"));
		Assert.AreEqual("do\n  end", planned.Text);
	}

	[TestMethod]
	public void Plan_AdjustIndentationOnAnUnindentedLine_AddsNoIndentation()
	{
		CompletionInsertion planned = PlanOnLine(line: "fun", column: 0, insertion: Resolve("do\n\tx\nend"));
		Assert.AreEqual("do\n\tx\nend", planned.Text);
	}

	[TestMethod]
	public void Plan_AdjustIndentationWithAnIndentationUnit_ReplacesEachTabOfTheLeadingWhitespace()
	{
		CompletionInsertion planned = PlanOnLine(
			line: "  wh",
			column: 2,
			insertion: Resolve("while x do\n\t\tbody\t\n\tend"),
			indentationUnit: "    "
		);

		// A tab inside the text of a line is not indentation and stays.
		Assert.AreEqual("while x do\n          body\t\n      end", planned.Text);
	}

	[TestMethod]
	public void Plan_AdjustIndentationWithoutAnIndentationUnit_KeepsTheTabsOfTheText()
	{
		CompletionInsertion planned = PlanOnLine(line: "  wh", column: 2, insertion: Resolve("while x do\n\tend"));
		Assert.AreEqual("while x do\n  \tend", planned.Text);
	}

	[TestMethod]
	public void Plan_AsIs_KeepsTheWhitespaceOfTheText()
	{
		CompletionInsertion planned = PlanOnLine(
			line: "  wh",
			column: 2,
			insertion: Resolve("while x do\n\t\tbody\nend"),
			mode: CompletionInsertTextMode.AsIs,
			indentationUnit: "    "
		);

		Assert.AreEqual("while x do\n\t\tbody\nend", planned.Text);
	}

	[TestMethod]
	public void Plan_LineTerminators_TakeTheStyleOfTheLineTheInsertionLandsOn()
	{
		CompletionInsertion planned = Plan(document: "a\r\n  wh\r\nb", offset: 5, insertion: Resolve("do\nx\r\ny\rz"));
		Assert.AreEqual("do\r\n  x\r\n  y\r\n  z", planned.Text);
	}

	[TestMethod]
	public void Plan_AsIs_StillTakesTheLineTerminatorOfTheDocument()
	{
		CompletionInsertion planned = Plan(document: "a\r\nwh", offset: 3, insertion: Resolve("do\nend"), mode: CompletionInsertTextMode.AsIs);
		Assert.AreEqual("do\r\nend", planned.Text);
	}

	[TestMethod]
	public void Plan_LastLineWithoutATerminator_TakesTheTerminatorOfTheLineBefore()
	{
		CompletionInsertion planned = Plan(document: "a\nb\r\n  wh", offset: 7, insertion: Resolve("do\nend"));
		Assert.AreEqual("do\r\n  end", planned.Text);
	}

	[TestMethod]
	public void Plan_DocumentWithoutALineTerminator_TakesThePlatformTerminator()
	{
		var request = new CompletionInsertionPlanRequest(
			Snapshot: new StringTextSnapshot("wh"),
			ReplacementOffset: 0,
			Insertion: Resolve("do\nend"),
			Mode: CompletionInsertTextMode.AdjustIndentation
		);

		Assert.AreEqual($"do{Environment.NewLine}end", CompletionInsertionPlanner.Plan(request).Text);
	}

	[TestMethod]
	public void Plan_TextThatEndsWithALineTerminator_IndentsTheLineAfterIt()
	{
		CompletionInsertion planned = PlanOnLine(line: "  wh", column: 2, insertion: Resolve("do\n"));
		Assert.AreEqual("do\n  ", planned.Text);
	}

	[TestMethod]
	public void Plan_FunctionSnippet_RemapsTheCaretAndEveryTabstopToTheIndentedText()
	{
		CompletionInsertion planned = PlanOnLine(line: "  fun", column: 2, insertion: Resolve(FunctionSnippet), indentationUnit: "  ");

		const string expected = "function name(args)\n    \n  end";

		Assert.AreEqual(expected, planned.Text);
		Assert.AreEqual(expected.IndexOf("\n    ", StringComparison.Ordinal) + "\n    ".Length, planned.CaretOffsetInText);
		Assert.IsNotNull(planned.Placeholders);
		Assert.AreSequenceEqual([1, 2, 0], [.. planned.Placeholders.Select(placeholder => placeholder.Index)]);

		// Each tabstop still covers the text it covered, and the final one sits where the caret is.
		Assert.AreEqual("name", Cut(planned, 0));
		Assert.AreEqual("args", Cut(planned, 1));
		Assert.AreEqual(string.Empty, Cut(planned, 2));
		Assert.AreEqual(planned.CaretOffsetInText, planned.Placeholders[2].Range.EndOffset);
	}

	[TestMethod]
	public void Plan_TabstopAtTheStartOfAContinuationLine_StaysInFrontOfTheTextOfThatLine()
	{
		CompletionInsertion planned = PlanOnLine(line: "    x", column: 4, insertion: Resolve("do\n${1:body}\nend"));

		Assert.AreEqual("do\n    body\n    end", planned.Text);
		Assert.AreEqual("body", Cut(planned, 0));
	}

	[TestMethod]
	public void Plan_MirroredTabstopsOnDifferentLines_KeepTheirOwnText()
	{
		CompletionInsertion planned = PlanOnLine(line: "  l", column: 2, insertion: Resolve("for ${1:i} do\n\tuse(${1:i})\nend"));

		Assert.AreEqual("for i do\n  \tuse(i)\n  end", planned.Text);
		Assert.AreEqual("i", Cut(planned, 0));
		Assert.AreEqual("i", Cut(planned, 1));
	}

	[TestMethod]
	public void Plan_CrLfInTheText_KeepsATabstopOnTheTextItCovered()
	{
		CompletionInsertion planned = Plan(document: "x\r\n  wh", offset: 5, insertion: Resolve("a\r\n${1:b}\r\nc"));

		Assert.AreEqual("a\r\n  b\r\n  c", planned.Text);
		Assert.AreEqual("b", Cut(planned, 0));
	}

	[TestMethod]
	public void Plan_PlaceholderBeyondTheText_ThrowsArgumentOutOfRangeException()
	{
		var insertion = new CompletionInsertion("a\nb", CaretOffsetInText: null)
		{
			Placeholders = [new SnippetPlaceholder(Index: 1, Range: new TextRange(2, 5), Choices: null)],
		};

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PlanOnLine(line: "  x", column: 2, insertion));
	}

	[TestMethod]
	public void Plan_CaretBeyondTheText_IsLeftForTheCommitPlanToClamp()
	{
		var insertion = new CompletionInsertion("a\nb", CaretOffsetInText: 40);
		Assert.AreEqual(40, PlanOnLine(line: "  x", column: 2, insertion).CaretOffsetInText);
	}

	[TestMethod]
	public void Plan_TextWithoutAChange_ReturnsTheInsertion()
	{
		CompletionInsertion insertion = Resolve("do\nend");
		Assert.AreEqual(insertion, PlanOnLine(line: "fun", column: 0, insertion));
	}

	// The document is a first line, so that its line terminator is the line feed and not the platform's, and the line the insertion lands on.
	private static CompletionInsertion PlanOnLine(
		string line,
		int column,
		CompletionInsertion insertion,
		CompletionInsertTextMode mode = CompletionInsertTextMode.AdjustIndentation,
		string? indentationUnit = null
	)
	{
		return Plan(document: "x\n" + line, offset: 2 + column, insertion, mode, indentationUnit);
	}

	private static CompletionInsertion Plan(
		string document,
		int offset,
		CompletionInsertion insertion,
		CompletionInsertTextMode mode = CompletionInsertTextMode.AdjustIndentation,
		string? indentationUnit = null
	)
	{
		var request = new CompletionInsertionPlanRequest(
			Snapshot: new StringTextSnapshot(document),
			ReplacementOffset: offset,
			insertion,
			mode,
			indentationUnit
		);

		return CompletionInsertionPlanner.Plan(request);
	}

	private static CompletionInsertion Resolve(string snippetText)
	{
		var item = new CompletionItem("item") { InsertText = snippetText, InsertTextFormat = CompletionInsertTextFormat.Snippet };
		return CompletionInsertionResolver.Resolve(item);
	}

	private static string Cut(CompletionInsertion insertion, int placeholderIndex)
	{
		TextRange range = insertion.Placeholders![placeholderIndex].Range;
		return insertion.Text.Substring(range.Offset, range.Length);
	}
}
