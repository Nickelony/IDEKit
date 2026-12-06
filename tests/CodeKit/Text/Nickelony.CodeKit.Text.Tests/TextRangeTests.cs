namespace Nickelony.CodeKit.Text.Tests;

[TestClass]
public sealed class TextRangeTests
{
	[TestMethod]
	public void ConstructionAndGetText_ValidateZeroBasedRange()
	{
		var range = new TextRange(1, 1);

		Assert.AreEqual(2, range.EndOffset);
		Assert.AreEqual("\u00E9", range.GetText("a\u00E9bc"));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TextRange(-1, 0));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => range.GetText("a"));
	}

	[TestMethod]
	public void EqualityAndFormatting_UseOffsetAndLength()
	{
		var range = new TextRange(1, 2);
		var same = new TextRange(1, 2);
		var different = new TextRange(2, 1);

		Assert.IsTrue(range == same);
		Assert.IsFalse(range != same);
		Assert.IsTrue(range != different);
		Assert.AreEqual(range, same);
		Assert.AreEqual(range.GetHashCode(), same.GetHashCode());
		Assert.AreEqual("[1..3)", range.ToString());
	}

	[TestMethod]
	public void GetText_OutOfRange_NamesTextAndOffendingComponent()
	{
		ArgumentOutOfRangeException beyondText = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TextRange(3, 0).GetText("ab"));
		ArgumentOutOfRangeException beyondRange = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TextRange(1, 5).GetText("ab"));

		// The text is the argument that cannot satisfy the range, and each message identifies
		// the offending component with its value.
		Assert.AreEqual("text", beyondText.ParamName);
		Assert.AreEqual("text", beyondRange.ParamName);
		Assert.Contains("offset (3)", beyondText.Message);
		Assert.Contains("length 2", beyondText.Message);
		Assert.Contains("end (6)", beyondRange.Message);
		Assert.Contains("length 2", beyondRange.Message);
	}

	[TestMethod]
	public void Constructor_RangeEndBeyondMaximumOffset_Throws()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TextRange(int.MaxValue, 1));

		// A range whose end is exactly int.MaxValue is still representable.
		var range = new TextRange(int.MaxValue - 1, 1);

		Assert.AreEqual(int.MaxValue, range.EndOffset);
	}

	[TestMethod]
	public void FitsWithin_AcceptsTheEndPositionAndRejectsARangePastTheEnd()
	{
		// An empty range at the very end of the text fits, and so does a range that ends exactly there.
		Assert.IsTrue(new TextRange(2, 0).FitsWithin(2));
		Assert.IsTrue(new TextRange(0, 2).FitsWithin(2));

		// An offset past the end and a range that extends past it do not fit.
		Assert.IsFalse(new TextRange(3, 0).FitsWithin(2));
		Assert.IsFalse(new TextRange(1, 2).FitsWithin(2));

		// A negative length is not representable, so the predicate is safe on an empty text.
		Assert.IsTrue(new TextRange(0, 0).FitsWithin(0));
		Assert.IsFalse(new TextRange(1, 0).FitsWithin(0));

		// A negative text length, which only a faulty snapshot reports, contains no range.
		Assert.IsFalse(new TextRange(0, 0).FitsWithin(-1));
	}

	[TestMethod]
	public void GetTextFromSnapshot_ReturnsTheSnapshotText()
	{
		var snapshot = new StringTextSnapshot("ab\ncd");
		var range = new TextRange(1, 3);

		Assert.AreEqual("b\nc", range.GetTextFrom(snapshot));
	}

	[TestMethod]
	public void GetTextFromSnapshot_OutOfRange_NamesSnapshotAndOffendingComponent()
	{
		var snapshot = new StringTextSnapshot("ab");

		ArgumentOutOfRangeException beyondText = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TextRange(3, 0).GetTextFrom(snapshot));
		ArgumentOutOfRangeException beyondRange = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TextRange(1, 5).GetTextFrom(snapshot));

		// The snapshot overload carries the same component-and-value message contract as the string
		// overload, naming the snapshot as the argument that cannot satisfy the range.
		Assert.AreEqual("snapshot", beyondText.ParamName);
		Assert.AreEqual("snapshot", beyondRange.ParamName);
		Assert.Contains("offset (3)", beyondText.Message);
		Assert.Contains("length 2", beyondText.Message);
		Assert.Contains("end (6)", beyondRange.Message);
	}

	[TestMethod]
	public void GetTextFromSnapshot_NullSnapshot_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new TextRange(0, 0).GetTextFrom((ITextSnapshot)null!));

	[TestMethod]
	public void FromBounds_StartAndEnd_BuildsTheRange()
	{
		Assert.AreEqual(new TextRange(2, 3), TextRange.FromBounds(2, 5));
		Assert.AreEqual(new TextRange(4, 0), TextRange.FromBounds(4, 4));
		Assert.AreEqual(new TextRange(int.MaxValue, 0), TextRange.FromBounds(int.MaxValue, int.MaxValue));
	}

	[TestMethod]
	public void FromBounds_InvalidBounds_NamesTheOffendingArgument()
	{
		ArgumentOutOfRangeException negativeStart = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TextRange.FromBounds(-1, 3));
		ArgumentOutOfRangeException reversed = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TextRange.FromBounds(5, 2));

		Assert.AreEqual("startOffset", negativeStart.ParamName);
		Assert.AreEqual("endOffset", reversed.ParamName);
	}

	[TestMethod]
	public void IntersectsWith_OverlappingRanges_IsTrueInBothDirections()
	{
		var range = TextRange.FromBounds(5, 10);

		Assert.IsTrue(range.IntersectsWith(TextRange.FromBounds(0, 6)));
		Assert.IsTrue(range.IntersectsWith(TextRange.FromBounds(9, 20)));
		Assert.IsTrue(range.IntersectsWith(TextRange.FromBounds(6, 8)));
		Assert.IsTrue(TextRange.FromBounds(0, 6).IntersectsWith(range));
	}

	[TestMethod]
	public void IntersectsWith_TouchingRanges_IsTrue()
	{
		var range = TextRange.FromBounds(5, 10);

		Assert.IsTrue(range.IntersectsWith(TextRange.FromBounds(0, 5)));
		Assert.IsTrue(range.IntersectsWith(TextRange.FromBounds(10, 20)));
		Assert.IsTrue(TextRange.FromBounds(10, 20).IntersectsWith(range));
	}

	[TestMethod]
	public void IntersectsWith_EmptyRange_MatchesInsideAndAtEitherBoundaryOfTheOther()
	{
		var range = TextRange.FromBounds(5, 10);

		Assert.IsTrue(range.IntersectsWith(new TextRange(5, 0)));
		Assert.IsTrue(range.IntersectsWith(new TextRange(7, 0)));
		Assert.IsTrue(range.IntersectsWith(new TextRange(10, 0)));
		Assert.IsTrue(new TextRange(7, 0).IntersectsWith(range));
	}

	[TestMethod]
	public void IntersectsWith_DisjointRanges_IsFalse()
	{
		var range = TextRange.FromBounds(5, 10);

		Assert.IsFalse(range.IntersectsWith(TextRange.FromBounds(0, 4)));
		Assert.IsFalse(range.IntersectsWith(TextRange.FromBounds(11, 20)));
		Assert.IsFalse(range.IntersectsWith(new TextRange(4, 0)));
		Assert.IsFalse(range.IntersectsWith(new TextRange(11, 0)));
		Assert.IsFalse(new TextRange(11, 0).IntersectsWith(range));
	}

	[TestMethod]
	public void IntersectsWith_TwoEmptyRanges_MatchWhenTheyShareAnOffset()
	{
		Assert.IsTrue(new TextRange(7, 0).IntersectsWith(new TextRange(7, 0)));
		Assert.IsFalse(new TextRange(7, 0).IntersectsWith(new TextRange(8, 0)));
	}

	[TestMethod]
	public void IntersectsWith_RangesAtTheMaximumOffset_DoNotOverflow()
	{
		var atMaximum = new TextRange(int.MaxValue, 0);

		Assert.IsTrue(atMaximum.IntersectsWith(TextRange.FromBounds(int.MaxValue - 1, int.MaxValue)));
		Assert.IsFalse(atMaximum.IntersectsWith(TextRange.FromBounds(0, 5)));
	}

	[TestMethod]
	[DataRow(4, false)]
	[DataRow(5, true)]
	[DataRow(9, true)]
	[DataRow(10, false)]
	[DataRow(11, false)]
	public void ContainsOffset_IsHalfOpen_TheStartIsInAndTheEndIsOut(int offset, bool expected) =>
		Assert.AreEqual(expected, TextRange.FromBounds(5, 10).Contains(offset));

	[TestMethod]
	public void ContainsOffset_AnEmptyRange_ContainsNothing()
	{
		var empty = new TextRange(7, 0);

		Assert.IsFalse(empty.Contains(6));
		Assert.IsFalse(empty.Contains(7));
		Assert.IsFalse(empty.Contains(8));
	}

	[TestMethod]
	[DataRow(4, false)]
	[DataRow(5, true)]
	[DataRow(10, true)]
	[DataRow(11, false)]
	public void Touches_IsClosed_BothEndsCount(int offset, bool expected) => Assert.AreEqual(expected, TextRange.FromBounds(5, 10).Touches(offset));

	[TestMethod]
	public void Touches_AnEmptyRange_TouchesItsOwnOffset()
	{
		var empty = new TextRange(7, 0);

		Assert.IsTrue(empty.Touches(7));
		Assert.IsFalse(empty.Touches(6));
		Assert.IsFalse(empty.Touches(8));
	}

	[TestMethod]
	public void ContainsRange_AnEnclosedRange_IsTrue()
	{
		var range = TextRange.FromBounds(5, 10);

		Assert.IsTrue(range.Contains(range));
		Assert.IsTrue(range.Contains(TextRange.FromBounds(6, 9)));
		Assert.IsTrue(range.Contains(TextRange.FromBounds(5, 7)));
		Assert.IsTrue(range.Contains(TextRange.FromBounds(8, 10)));
		Assert.IsTrue(range.Contains(new TextRange(5, 0)));
		Assert.IsTrue(range.Contains(new TextRange(10, 0)));
	}

	[TestMethod]
	public void ContainsRange_ARangeThatReachesOut_IsFalse()
	{
		var range = TextRange.FromBounds(5, 10);

		Assert.IsFalse(range.Contains(TextRange.FromBounds(4, 8)));
		Assert.IsFalse(range.Contains(TextRange.FromBounds(8, 11)));
		Assert.IsFalse(range.Contains(TextRange.FromBounds(0, 20)));
		Assert.IsFalse(range.Contains(new TextRange(4, 0)));
		Assert.IsFalse(range.Contains(new TextRange(11, 0)));
		Assert.IsFalse(TextRange.FromBounds(6, 9).Contains(range));
	}

	[TestMethod]
	public void OverlapsWith_RangesThatShareACharacter_IsTrueInBothDirections()
	{
		var range = TextRange.FromBounds(5, 10);

		Assert.IsTrue(range.OverlapsWith(TextRange.FromBounds(0, 6)));
		Assert.IsTrue(range.OverlapsWith(TextRange.FromBounds(9, 20)));
		Assert.IsTrue(range.OverlapsWith(TextRange.FromBounds(6, 8)));
		Assert.IsTrue(range.OverlapsWith(TextRange.FromBounds(0, 20)));
		Assert.IsTrue(TextRange.FromBounds(0, 6).OverlapsWith(range));
	}

	[TestMethod]
	public void OverlapsWith_TouchingRanges_IsFalse_WhereIntersectsWithIsTrue()
	{
		var range = TextRange.FromBounds(5, 10);

		Assert.IsFalse(range.OverlapsWith(TextRange.FromBounds(0, 5)));
		Assert.IsFalse(range.OverlapsWith(TextRange.FromBounds(10, 20)));
		Assert.IsTrue(range.IntersectsWith(TextRange.FromBounds(10, 20)));
	}

	[TestMethod]
	public void OverlapsWith_AnEmptyRange_SharesNoCharacterWithAnyRange()
	{
		var range = TextRange.FromBounds(5, 10);

		Assert.IsFalse(range.OverlapsWith(new TextRange(7, 0)));
		Assert.IsFalse(new TextRange(7, 0).OverlapsWith(range));
		Assert.IsFalse(new TextRange(7, 0).OverlapsWith(new TextRange(7, 0)));
	}

	[TestMethod]
	public void OverlapsWith_RangesAtTheMaximumOffset_DoNotOverflow()
	{
		var atMaximum = TextRange.FromBounds(int.MaxValue - 1, int.MaxValue);

		Assert.IsTrue(atMaximum.OverlapsWith(atMaximum));
		Assert.IsFalse(atMaximum.OverlapsWith(TextRange.FromBounds(0, 5)));
	}

	[TestMethod]
	public void IsEmpty_ReflectsZeroLength()
	{
		Assert.IsTrue(new TextRange(4, 0).IsEmpty);
		Assert.IsFalse(new TextRange(4, 1).IsEmpty);
	}

	[TestMethod]
	public void ToString_UsesHalfOpenIntervalNotation() => Assert.AreEqual("[4..10)", new TextRange(4, 6).ToString());
}
