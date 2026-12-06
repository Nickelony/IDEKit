namespace Nickelony.CodeKit.Editor.Tests;

/// <summary>
/// Verifies that <see cref="IndentationCaretMapper"/> keeps the visual column of an offset
/// inside a converted indentation.
/// </summary>
[TestClass]
public sealed class IndentationCaretMapperTests
{
	private static int Map(string text, bool toTabs, int offset, int size = 4)
	{
		var snapshot = new StringTextSnapshot(text);

		IReadOnlyList<TextIncrementalEdit> plan = toTabs
			? IndentationConversionPlanner.PlanToTabs(snapshot, size, IndentationConversionOptions.Default).Edits
			: IndentationConversionPlanner.PlanToSpaces(snapshot, size, IndentationConversionOptions.Default).Edits;

		return IndentationCaretMapper.MapOffset(edits: TextEditKernel.Prepare(snapshot, plan).Edits, before: snapshot, offset, indentationSize: size);
	}

	[TestMethod]
	[DataRow(2, 2, DisplayName = "TheStartOfTheIndentation")]
	[DataRow(3, 2, DisplayName = "InsideTheFirstTab")]
	[DataRow(6, 3, DisplayName = "AfterTheFirstTab")]
	[DataRow(8, 3, DisplayName = "InsideTheSecondTab")]
	[DataRow(10, 4, DisplayName = "TheEndOfTheIndentation")]
	public void MapOffset_SpacesToTabs_KeepsTheColumnAndStopsBeforeATabItIsInside(int offset, int expected) =>
		Assert.AreEqual(expected, Map("a\n        b\n", toTabs: true, offset));

	[TestMethod]
	[DataRow(2, 2, DisplayName = "TheStartOfTheIndentation")]
	[DataRow(3, 6, DisplayName = "AfterTheFirstTab")]
	[DataRow(4, 10, DisplayName = "TheEndOfTheIndentation")]
	public void MapOffset_TabsToSpaces_KeepsTheColumn(int offset, int expected) =>
		Assert.AreEqual(expected, Map("a\n\t\tb\n", toTabs: false, offset));

	[TestMethod]
	public void MapOffset_AMixedIndentation_CountsATabToTheNextStop()
	{
		// Two spaces and a tab reach column 4, and the tab converts to two spaces.
		Assert.AreEqual(6, Map("a\n  \tb\n", toTabs: false, offset: 5));
		Assert.AreEqual(4, Map("a\n  \tb\n", toTabs: false, offset: 4));
	}

	[TestMethod]
	public void MapOffset_AnOffsetOutsideTheIndentation_MapsLikeThePreparedEdits()
	{
		var snapshot = new StringTextSnapshot("a\n\tb\nc");
		PreparedTextEdits edits = TextEditKernel.Prepare(snapshot, IndentationConversionPlanner.PlanToSpaces(snapshot, 4, IndentationConversionOptions.Default).Edits).Edits;

		foreach (int offset in new[] { 0, 1, 4, 5, 6 })
			Assert.AreEqual(edits.MapOffset(offset), IndentationCaretMapper.MapOffset(edits, before: snapshot, offset, indentationSize: 4));
	}

	[TestMethod]
	public void MapOffset_UsesTheIndentationSize() => Assert.AreEqual(2 + 2, Map(text: "a\n\tb\n", toTabs: false, offset: 3, size: 2));

	[TestMethod]
	[DataRow(0, DisplayName = "Zero")]
	[DataRow(-4, DisplayName = "Negative")]
	[DataRow(1001, DisplayName = "PastTheMaximum")]
	public void MapOffset_AnInvalidSize_ThrowsEvenForAnOffsetOutsideEveryReplacedIndentation(int size)
	{
		var snapshot = new StringTextSnapshot("a\n\tb\nc");
		PreparedTextEdits edits = TextEditKernel
			.Prepare(snapshot, IndentationConversionPlanner.PlanToSpaces(snapshot, 4, IndentationConversionOptions.Default).Edits)
			.Edits;

		var exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			IndentationCaretMapper.MapOffset(edits, before: snapshot, offset: 0, indentationSize: size)
		);

		Assert.AreEqual("indentationSize", exception.ParamName);
	}

	[TestMethod]
	public void MapOffset_InvalidArguments_Throw()
	{
		var snapshot = new StringTextSnapshot("\ta");
		PreparedTextEdits edits = TextEditKernel.Prepare(snapshot, IndentationConversionPlanner.PlanToSpaces(snapshot, 4, IndentationConversionOptions.Default).Edits).Edits;

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			IndentationCaretMapper.MapOffset(edits: null!, before: snapshot, offset: 0, indentationSize: 4)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() => IndentationCaretMapper.MapOffset(edits, before: null!, offset: 0, indentationSize: 4));

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			IndentationCaretMapper.MapOffset(edits, before: snapshot, offset: -1, indentationSize: 4)
		);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			IndentationCaretMapper.MapOffset(edits, before: snapshot, offset: 3, indentationSize: 4)
		);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			IndentationCaretMapper.MapOffset(edits, before: snapshot, offset: 0, indentationSize: 0)
		);
	}
}
