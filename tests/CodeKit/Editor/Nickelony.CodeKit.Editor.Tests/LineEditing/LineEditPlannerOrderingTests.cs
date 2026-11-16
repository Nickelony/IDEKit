using static Nickelony.CodeKit.Editor.Tests.LineEditPlannerTestHelpers;

namespace Nickelony.CodeKit.Editor.Tests;

/// <summary>
/// Verifies the commands that sort, reverse, deduplicate and trim the lines of the selection, over text snapshots.
/// </summary>
[TestClass]
public sealed class LineEditPlannerOrderingTests
{
	[TestMethod]
	public void SortLinesAscending_OrdersTheSelectedLinesAndSelectsThem() =>
		Assert.AreEqual("[a\nb\nc]", Run("[b\na\nc]", LineEditKind.SortLinesAscending));

	[TestMethod]
	public void SortLinesDescending_OrdersTheSelectedLinesFromTheLastToTheFirst() =>
		Assert.AreEqual("[c\nb\na]", Run("[b\na\nc]", LineEditKind.SortLinesDescending));

	[TestMethod]
	public void SortLinesAscending_ComparesByCodePoint_SoCapitalsComeFirst() =>
		Assert.AreEqual("[B\na\nb]", Run("[b\nB\na]", LineEditKind.SortLinesAscending));

	[TestMethod]
	public void SortLinesAscending_KeepsFoldsWithEqualFirstLinesInTheirOrder() =>
		Assert.AreEqual("[a\nb\n1\nb\n2]", Run("[b\n1\nb\n2\na]", LineEditKind.SortLinesAscending, new TextRange(1, 2), new TextRange(5, 2)));

	[TestMethod]
	public void SortLinesAscending_OfAnAlreadySortedBlock_ChangesNothing() =>
		Assert.AreEqual(Unchanged, Run("[a\nb\nc]", LineEditKind.SortLinesAscending));

	[TestMethod]
	public void SortLinesAscending_OfOneLine_ChangesNothing() => Assert.AreEqual(Unchanged, Run("b|\na", LineEditKind.SortLinesAscending));

	[TestMethod]
	public void SortLinesAscending_InAnEmptyText_ChangesNothing() => Assert.AreEqual(Unchanged, Run("|", LineEditKind.SortLinesAscending));

	[TestMethod]
	public void SortLinesAscending_OfASelectionAcrossPartOfTheLines_SortsTheWholeLines() =>
		Assert.AreEqual("x\n[a2\nb1\nc3]\ny", Run("x\nb[1\na2\nc]3\ny", LineEditKind.SortLinesAscending));

	[TestMethod]
	public void SortLinesAscending_OfASelectionThatEndsAtALineStart_LeavesThatLineOut() =>
		Assert.AreEqual("[a\nb]\nc", Run("[b\na\n]c", LineEditKind.SortLinesAscending));

	[TestMethod]
	public void SortLinesAscending_WithCrlf_KeepsTheTerminators() =>
		Assert.AreEqual("[a\r\nb\r\nc]\r\n", Run("[b\r\na\r\nc]\r\n", LineEditKind.SortLinesAscending));

	[TestMethod]
	public void SortLinesAscending_WithMixedTerminators_KeepsTheTerminatorOfEachPosition() =>
		Assert.AreEqual("[a\r\nb\nc]", Run("[b\r\na\nc]", LineEditKind.SortLinesAscending));

	[TestMethod]
	public void SortLinesAscending_OfTheLastLinesWithoutATerminator_KeepsTheTextWithoutOne() =>
		Assert.AreEqual("a\n[b\nc]", Run("a\n[c\nb]", LineEditKind.SortLinesAscending));

	[TestMethod]
	public void SortLinesAscending_MovesACollapsedFoldWholeAndSortsByItsFirstLine() =>
		Assert.AreEqual("[a\nb\nb1\nb2]", Run("[b\nb1\nb2\na]", LineEditKind.SortLinesAscending, new TextRange(1, 6)));

	[TestMethod]
	public void ReverseLines_ReversesTheSelectedLines() => Assert.AreEqual("[c\nb\na]", Run("[a\nb\nc]", LineEditKind.ReverseLines));

	[TestMethod]
	public void ReverseLines_OfTwoLinesWithCrlf_SwapsThemAndKeepsTheTerminator() =>
		Assert.AreEqual("[b\r\na]\r\nc", Run("[a\r\nb]\r\nc", LineEditKind.ReverseLines));

	[TestMethod]
	public void ReverseLines_OfLinesThatReadTheSameBothWays_ChangesNothing() =>
		Assert.AreEqual(Unchanged, Run("[a\nb\na]", LineEditKind.ReverseLines));

	[TestMethod]
	public void ReverseLines_OfOneLine_ChangesNothing() => Assert.AreEqual(Unchanged, Run("a|", LineEditKind.ReverseLines));

	[TestMethod]
	public void ReverseLines_MovesACollapsedFoldWhole() =>
		Assert.AreEqual("[a\nb\nb1\nb2]", Run("[b\nb1\nb2\na]", LineEditKind.ReverseLines, new TextRange(1, 6)));

	[TestMethod]
	public void RemoveDuplicateLines_KeepsTheFirstOfEachLine() =>
		Assert.AreEqual("[a\nb\nc]", Run("[a\nb\na\nc\nb]", LineEditKind.RemoveDuplicateLines));

	[TestMethod]
	public void RemoveDuplicateLines_OfARunOfDuplicates_RemovesTheRunWithItsTerminators() =>
		Assert.AreEqual("[a\nb]", Run("[a\na\na\nb]", LineEditKind.RemoveDuplicateLines));

	[TestMethod]
	public void RemoveDuplicateLines_OfARunThatEndsTheText_RemovesTheTerminatorBeforeIt() =>
		Assert.AreEqual("[a\nb]", Run("[a\nb\nb\nb]", LineEditKind.RemoveDuplicateLines));

	[TestMethod]
	public void RemoveDuplicateLines_OfABlockInsideTheText_KeepsTheLinesAround() =>
		Assert.AreEqual("[a\nb]\nc", Run("[a\nb\nb]\nc", LineEditKind.RemoveDuplicateLines));

	[TestMethod]
	public void RemoveDuplicateLines_ComparesTheWholeLineIncludingItsWhitespace() =>
		Assert.AreEqual(Unchanged, Run("[a\n a\na ]", LineEditKind.RemoveDuplicateLines));

	[TestMethod]
	public void RemoveDuplicateLines_RemovesRepeatedEmptyLines() =>
		Assert.AreEqual("[a\n\nb\nc]", Run("[a\n\nb\n\nc]", LineEditKind.RemoveDuplicateLines));

	[TestMethod]
	public void RemoveDuplicateLines_WithCrlf_KeepsTheTerminatorsOfTheKeptLines() =>
		Assert.AreEqual("[a\r\nb]", Run("[a\r\na\r\nb]", LineEditKind.RemoveDuplicateLines));

	[TestMethod]
	public void RemoveDuplicateLines_WhenTheRemovedLineHasALongerTerminatorThanTheOneBeforeIt_KeepsTheBlockEndInsideTheText() =>
		Assert.AreEqual("|\nx", Run("[\n\r\n]x", LineEditKind.RemoveDuplicateLines));

	[TestMethod]
	public void RemoveDuplicateLines_WhenTheRemovedLineHasACrlf_EndsTheBlockWhereTheKeptLinesEnd() =>
		Assert.AreEqual("[ab]\nx", Run("[ab\nab\r\n]x", LineEditKind.RemoveDuplicateLines));

	[TestMethod]
	public void RemoveDuplicateLines_WhenTheKeptLineHasACrlf_NeverEndsTheBlockBetweenTheCrAndTheLf() =>
		Assert.AreEqual("[ab]\r\nx", Run("[ab\r\nab\n]x", LineEditKind.RemoveDuplicateLines));

	[TestMethod]
	public void RemoveDuplicateLines_OfASelectionEndingAtALineStart_LeavesThatLineOut() =>
		Assert.AreEqual("[a]\n", Run("[a\na\n]", LineEditKind.RemoveDuplicateLines));

	[TestMethod]
	public void RemoveDuplicateLines_WithNoDuplicate_ChangesNothing() =>
		Assert.AreEqual(Unchanged, Run("[a\nb\nc]", LineEditKind.RemoveDuplicateLines));

	[TestMethod]
	public void RemoveDuplicateLines_OfOneLine_ChangesNothing() => Assert.AreEqual(Unchanged, Run("a|", LineEditKind.RemoveDuplicateLines));

	[TestMethod]
	public void RemoveDuplicateLines_ComparesACollapsedFoldAsOneUnit() =>
		Assert.AreEqual("[b\nb1\nb2]", Run("[b\nb1\nb2\nb\nb1\nb2]", LineEditKind.RemoveDuplicateLines, new TextRange(1, 6), new TextRange(9, 6)));

	[TestMethod]
	public void TrimTrailingWhitespace_OfTheCaretLine_RemovesItsSpacesAndTabsAndKeepsTheCaretAtTheNewEnd() =>
		Assert.AreEqual("a|\nb \nc", Run("a  |\nb \nc", LineEditKind.TrimTrailingWhitespace));

	[TestMethod]
	public void TrimTrailingWhitespace_OfASelection_TrimsEveryTouchedLine() =>
		Assert.AreEqual("[a\nb\nc]\nd ", Run("[a \nb\t\nc ]\nd ", LineEditKind.TrimTrailingWhitespace));

	[TestMethod]
	public void TrimTrailingWhitespace_LeavesTheLinesOutsideTheSelectionAlone() =>
		Assert.AreEqual("a \n[b\nc]\nd ", Run("a \n[b \nc ]\nd ", LineEditKind.TrimTrailingWhitespace));

	[TestMethod]
	public void TrimTrailingWhitespace_OfALineOfWhitespaceOnly_EmptiesIt() =>
		Assert.AreEqual("a\n|\nb", Run("a\n  |\nb", LineEditKind.TrimTrailingWhitespace));

	[TestMethod]
	public void TrimTrailingWhitespace_WithCrlf_KeepsTheTerminators() =>
		Assert.AreEqual("[a\r\nb]\r\n", Run("[a \r\nb\t]\r\n", LineEditKind.TrimTrailingWhitespace));

	[TestMethod]
	public void TrimTrailingWhitespace_WithTheCaretBeforeTheWhitespace_KeepsTheCaretWhereItIs() =>
		Assert.AreEqual("a|\nb", Run("a| \nb", LineEditKind.TrimTrailingWhitespace));

	[TestMethod]
	public void TrimTrailingWhitespace_KeepsOtherWhitespace() => Assert.AreEqual(Unchanged, Run("[a \nb\f]", LineEditKind.TrimTrailingWhitespace));

	[TestMethod]
	public void TrimTrailingWhitespace_OfTrimmedLines_ChangesNothing() =>
		Assert.AreEqual(Unchanged, Run("[a\n b]", LineEditKind.TrimTrailingWhitespace));

	[TestMethod]
	public void TrimTrailingWhitespace_InAnEmptyText_ChangesNothing() => Assert.AreEqual(Unchanged, Run("|", LineEditKind.TrimTrailingWhitespace));

	[TestMethod]
	public void TrimTrailingWhitespace_OfALineThatHeadsACollapsedFold_TrimsTheHiddenLinesToo() =>
		Assert.AreEqual("[a]\nb\nc", Run("[a ]\nb \nc ", LineEditKind.TrimTrailingWhitespace, new TextRange(2, 6)));
}
