using Nickelony.CodeKit.LanguageFeatures.Controllers.SemanticTokens;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

/// <summary>Every case moves the span [10, 15) through one change.</summary>
[TestClass]
public sealed class SemanticTokenMapperTests
{
	[TestMethod]
	[DataRow(2, 0, 3, false, 13, 18, DisplayName = "An insertion before the span moves it after the typed text")]
	[DataRow(2, 3, 0, false, 7, 12, DisplayName = "A deletion before the span moves it back")]
	[DataRow(8, 2, 5, false, 13, 18, DisplayName = "A replacement that ends where the span starts moves it by the length difference")]
	[DataRow(10, 0, 2, false, 12, 17, DisplayName = "Text typed at the start moves the span after it")]
	[DataRow(10, 0, 2, true, 12, 17, DisplayName = "Word characters typed at the start move the span after them")]
	[DataRow(20, 0, 4, true, 10, 15, DisplayName = "An insertion after the span leaves it")]
	[DataRow(15, 2, 0, false, 10, 15, DisplayName = "A deletion that starts where the span ends leaves it")]
	[DataRow(15, 0, 2, false, 10, 15, DisplayName = "Punctuation typed at the end leaves the span")]
	[DataRow(15, 0, 2, true, 10, 17, DisplayName = "Word characters typed at the end extend the span")]
	[DataRow(11, 2, 0, false, 10, 13, DisplayName = "A deletion inside the span shrinks it")]
	[DataRow(10, 2, 0, false, 10, 13, DisplayName = "A deletion of the first characters shrinks the span")]
	[DataRow(13, 2, 0, false, 10, 13, DisplayName = "A deletion of the last characters shrinks the span")]
	[DataRow(12, 0, 3, true, 10, 18, DisplayName = "Word characters typed inside the span extend it")]
	[DataRow(12, 1, 3, true, 10, 17, DisplayName = "Word characters that replace text inside the span change its length by the difference")]
	public void TryMap_KeepsTheSpanWhenTheChangeLeavesItNamingTheSameText(
		int offset,
		int removedLength,
		int insertedLength,
		bool insertsWordCharacters,
		int expectedStart,
		int expectedEnd
	)
	{
		int start = 10;
		int end = 15;

		Assert.IsTrue(SemanticTokenMapper.TryMap(ref start, ref end, new TextChange(offset, removedLength, insertedLength, insertsWordCharacters)));
		Assert.AreEqual(expectedStart, start);
		Assert.AreEqual(expectedEnd, end);
	}

	[TestMethod]
	[DataRow(12, 0, 1, false, DisplayName = "Punctuation typed inside the span splits it")]
	[DataRow(12, 1, 3, false, DisplayName = "Punctuation that replaces text inside the span ends it")]
	[DataRow(8, 4, 0, false, DisplayName = "A deletion across the start drops the span")]
	[DataRow(13, 4, 0, false, DisplayName = "A deletion across the end drops the span")]
	[DataRow(8, 4, 4, true, DisplayName = "A replacement across the start drops the span")]
	[DataRow(10, 5, 0, false, DisplayName = "A deletion of exactly the span drops it")]
	[DataRow(10, 5, 5, true, DisplayName = "A replacement of exactly the span drops it")]
	[DataRow(9, 7, 0, false, DisplayName = "A deletion that covers the span drops it")]
	public void TryMap_DropsTheSpanWhenTheChangeCrossesItOrSplitsIt(int offset, int removedLength, int insertedLength, bool insertsWordCharacters)
	{
		int start = 10;
		int end = 15;

		Assert.IsFalse(SemanticTokenMapper.TryMap(ref start, ref end, new TextChange(offset, removedLength, insertedLength, insertsWordCharacters)));
	}

	[TestMethod]
	public void TryMap_ChangeThatInsertsNothing_LeavesTheSpan()
	{
		int start = 10;
		int end = 15;

		Assert.IsTrue(SemanticTokenMapper.TryMap(ref start, ref end, new TextChange(12, 0, 0)));
		Assert.AreEqual(10, start);
		Assert.AreEqual(15, end);
	}
}
