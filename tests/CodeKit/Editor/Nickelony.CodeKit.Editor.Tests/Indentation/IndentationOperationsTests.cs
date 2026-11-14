namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class IndentationOperationsTests
{
	[TestMethod]
	[DataRow(false, 4, "\t", DisplayName = "TabMode")]
	[DataRow(true, 4, "    ", DisplayName = "Spaces")]
	[DataRow(true, 0, "    ", DisplayName = "FallsBackToFour")]
	public void CreateIndentationUnit_ReturnsExpectedUnit(bool convertTabsToSpaces, int indentationSize, string expected) =>
		Assert.AreEqual(expected, IndentationOperations.CreateIndentationUnit(convertTabsToSpaces, indentationSize));

	[TestMethod]
	[DataRow("", "    ", "", DisplayName = "EmptyIndentation")]
	[DataRow("  ", "    ", "", DisplayName = "ShorterThanUnit")]
	[DataRow("\t\t", "\t", "\t", DisplayName = "TwoTabs")]
	[DataRow("        ", "    ", "    ", DisplayName = "TwoUnits")]
	public void TruncateIndentationByUnitLength_RemovesOneUnit(string indentation, string unit, string expected) =>
		Assert.AreEqual(expected, IndentationOperations.TruncateIndentationByUnitLength(indentation, unit));

	[TestMethod]
	public void TruncateIndentationByUnitLength_MixedIndentation_TruncatesByUnitLength()
	{
		// The unit is never matched, so a tab unit removes one character from space indentation.
		Assert.AreEqual("     ", IndentationOperations.TruncateIndentationByUnitLength("      ", "\t"));
		Assert.AreEqual(" ", IndentationOperations.TruncateIndentationByUnitLength("  ", "\t"));
	}

	[TestMethod]
	public void TruncateIndentationByUnitLength_EmptyUnit_RemovesOneCharacter() =>
		Assert.AreEqual("ab", IndentationOperations.TruncateIndentationByUnitLength("abc", string.Empty));

	[TestMethod]
	public void TruncateIndentationByUnitLength_UnitLongerThanIndentation_RemovesWholeIndentation() =>
		Assert.AreEqual(string.Empty, IndentationOperations.TruncateIndentationByUnitLength("  ", "    "));

	[TestMethod]
	[DataRow("  ", "    ", 0, "  ", DisplayName = "ZeroLevels")]
	[DataRow("  ", "    ", 2, "          ", DisplayName = "TwoLevels")]
	public void BuildIndentation_ComposesBaseAndLevels(string baseIndentation, string unit, int level, string expected) =>
		Assert.AreEqual(expected, IndentationOperations.BuildIndentation(baseIndentation, unit, level));

	[TestMethod]
	public void BuildIndentation_NegativeLevel_ReturnsBaseIndentation() =>
		Assert.AreEqual("  ", IndentationOperations.BuildIndentation("  ", "    ", -3));

	[TestMethod]
	public void BuildIndentation_ManyLevels_AppendsEveryUnit()
	{
		string result = IndentationOperations.BuildIndentation(string.Empty, "\t", 10_000);

		Assert.AreEqual(10_000, result.Length);
		Assert.IsTrue(result.All(character => character == '\t'));
	}

	[TestMethod]
	[DataRow(0, ' ', 4, 1, DisplayName = "Space")]
	[DataRow(3, ' ', 4, 4, DisplayName = "SpaceAtTheLastColumnOfAStop")]
	[DataRow(0, '\t', 4, 4, DisplayName = "TabAtTheStart")]
	[DataRow(2, '\t', 4, 4, DisplayName = "TabInsideAStop")]
	[DataRow(4, '\t', 4, 8, DisplayName = "TabOnAStop")]
	[DataRow(5, '\t', 4, 8, DisplayName = "TabPastAStop")]
	public void AdvanceColumn_ReachesTheNextTabStopForATab(int column, char character, int indentationSize, int expected) =>
		Assert.AreEqual(expected, IndentationOperations.AdvanceColumn(column, character, indentationSize));

	[TestMethod]
	public void AdvanceColumn_InvalidArguments_Throw()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IndentationOperations.AdvanceColumn(-1, ' ', 4));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IndentationOperations.AdvanceColumn(0, '\t', 0));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IndentationOperations.AdvanceColumn(0, '\t', IndentationOperations.MaxSize + 1));
	}

	[TestMethod]
	[DataRow(0, 4, 0, DisplayName = "NoLeadingWhitespace")]
	[DataRow(1, 4, 1, DisplayName = "PartOfALevel")]
	[DataRow(4, 4, 1, DisplayName = "OneWholeLevel")]
	[DataRow(5, 4, 2, DisplayName = "OneLevelAndPartOfTheNext")]
	[DataRow(8, 4, 2, DisplayName = "TwoWholeLevels")]
	public void CountGuides_OneGuidePerReachedLevel(int columns, int indentationSize, int expected) =>
		Assert.AreEqual(expected, IndentationOperations.CountGuides(columns, indentationSize));

	[TestMethod]
	[DataRow(4, 4, 1, DisplayName = "SameLevel")]
	[DataRow(8, 8, 2, DisplayName = "SameDeeperLevel")]
	[DataRow(4, 8, 2, DisplayName = "ShallowerAboveTakesTheBodyGuide")]
	[DataRow(8, 4, 2, DisplayName = "ShallowerBelowTakesTheBodyGuide")]
	[DataRow(5, 8, 2, DisplayName = "PartOfTheShallowerLevel")]
	[DataRow(0, 4, 1, DisplayName = "FlushAboveTakesOneGuide")]
	[DataRow(0, 0, 0, DisplayName = "FlushOnBothSidesTakesNone")]
	public void CountBlankLineGuides_TakesTheGuidesOfTheNearestContentLines(int aboveColumns, int belowColumns, int expected) =>
		Assert.AreEqual(expected, IndentationOperations.CountBlankLineGuides(aboveColumns, belowColumns, 4));

	[TestMethod]
	[DataRow(null, 4, DisplayName = "NoContentLineAbove")]
	[DataRow(4, null, DisplayName = "NoContentLineBelow")]
	[DataRow(null, null, DisplayName = "NoContentLineOnEitherSide")]
	public void CountBlankLineGuides_NoContentLineInReach_TakesNoGuides(int? aboveColumns, int? belowColumns) =>
		Assert.AreEqual(0, IndentationOperations.CountBlankLineGuides(aboveColumns, belowColumns, 4));

	[TestMethod]
	public void CountBlankLineGuides_NegativeColumns_Throw()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IndentationOperations.CountBlankLineGuides(-1, 4, 4));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IndentationOperations.CountBlankLineGuides(4, -1, 4));
	}

	[TestMethod]
	[DataRow(0, 1, 0, DisplayName = "AFlushLineThatOpensABlockMarksTheBlock")]
	[DataRow(1, 2, 1, DisplayName = "AnIndentedLineThatOpensABlockMarksTheBlock")]
	[DataRow(2, 2, 1, DisplayName = "ALineInABlockTakesItsInnermostGuide")]
	[DataRow(2, 1, 1, DisplayName = "TheLastLineOfABlockTakesItsInnermostGuide")]
	[DataRow(1, 0, 0, DisplayName = "TheLastLineOfATopLevelBlock")]
	[DataRow(3, 0, 2, DisplayName = "TheLastLineOfADeepBlock")]
	public void GetActiveGuideLevel_MarksTheBlockALineOpensOrElseTheBlockItSitsIn(int lineGuides, int nextLineGuides, int expected) =>
		Assert.AreEqual(expected, IndentationOperations.GetActiveGuideLevel(lineGuides, nextLineGuides));

	[TestMethod]
	[DataRow(0, 0, DisplayName = "AFlushLineAmongFlushLines")]
	public void GetActiveGuideLevel_ALineInNoBlock_MarksNothing(int lineGuides, int nextLineGuides) =>
		Assert.IsNull(IndentationOperations.GetActiveGuideLevel(lineGuides, nextLineGuides));

	[TestMethod]
	public void GetActiveGuideLevel_NegativeGuides_Throw()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IndentationOperations.GetActiveGuideLevel(-1, 0));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IndentationOperations.GetActiveGuideLevel(0, -1));
	}
}
