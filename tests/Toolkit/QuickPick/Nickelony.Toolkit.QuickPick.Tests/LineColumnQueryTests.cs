namespace Nickelony.Toolkit.QuickPick.Tests;

/// <summary>Covers how the text a user types for a line, or a line and a column, is read.</summary>
[TestClass]
public sealed class LineColumnQueryTests
{
	[TestMethod]
	public void TryParse_ALine_HasNoColumn()
	{
		Assert.IsTrue(LineColumnQuery.TryParse("12", out LineColumnQuery query));
		Assert.AreEqual(new LineColumnQuery(12, null), query);
	}

	[TestMethod]
	public void TryParse_ALineAndAColumn_HasBoth()
	{
		Assert.IsTrue(LineColumnQuery.TryParse("12:5", out LineColumnQuery query));
		Assert.AreEqual(new LineColumnQuery(12, 5), query);
	}

	[TestMethod]
	public void TryParse_WhitespaceAroundTheNumbers_IsIgnored()
	{
		Assert.IsTrue(LineColumnQuery.TryParse("  12 : 5  ", out LineColumnQuery query));
		Assert.AreEqual(new LineColumnQuery(12, 5), query);
	}

	[TestMethod]
	public void TryParse_AnEmptyColumn_IsNoColumn()
	{
		Assert.IsTrue(LineColumnQuery.TryParse("12:", out LineColumnQuery withColon));
		Assert.IsTrue(LineColumnQuery.TryParse("12: ", out LineColumnQuery withSpace));
		Assert.AreEqual(new LineColumnQuery(12, null), withColon);
		Assert.AreEqual(new LineColumnQuery(12, null), withSpace);
	}

	[TestMethod]
	public void TryParse_ANumberTooLargeForAnInteger_CountsAsTheLargestInteger()
	{
		Assert.IsTrue(LineColumnQuery.TryParse("99999999999999999999:99999999999999999999", out LineColumnQuery query));
		Assert.AreEqual(new LineColumnQuery(int.MaxValue, int.MaxValue), query);
	}

	[TestMethod]
	[DataRow("12,5")]
	[DataRow("12#5")]
	[DataRow("  12 , 5 ")]
	[DataRow("12 # 5")]
	public void TryParse_ACommaOrAHashBetweenTheNumbers_ReadsAsTheColonDoes(string text)
	{
		Assert.IsTrue(LineColumnQuery.TryParse(text, out LineColumnQuery query));
		Assert.AreEqual(new LineColumnQuery(12, 5), query);
	}

	[TestMethod]
	[DataRow("12,")]
	[DataRow("12#")]
	public void TryParse_AnEmptyColumnAfterACommaOrAHash_IsNoColumn(string text)
	{
		Assert.IsTrue(LineColumnQuery.TryParse(text, out LineColumnQuery query));
		Assert.AreEqual(new LineColumnQuery(12, null), query);
	}

	[TestMethod]
	public void TryParse_ANegativeLine_KeepsTheSignForTheModeToCountFromTheEnd()
	{
		Assert.IsTrue(LineColumnQuery.TryParse("-3", out LineColumnQuery lineOnly));
		Assert.IsTrue(LineColumnQuery.TryParse(" -3 : 5 ", out LineColumnQuery withColumn));
		Assert.IsTrue(LineColumnQuery.TryParse("-3#5", out LineColumnQuery withHash));
		Assert.AreEqual(new LineColumnQuery(-3, null), lineOnly);
		Assert.AreEqual(new LineColumnQuery(-3, 5), withColumn);
		Assert.AreEqual(new LineColumnQuery(-3, 5), withHash);
	}

	[TestMethod]
	public void TryParse_ANegativeNumberTooLargeForAnInteger_CountsAsTheLargestMagnitude()
	{
		Assert.IsTrue(LineColumnQuery.TryParse("-99999999999999999999", out LineColumnQuery query));
		Assert.AreEqual(new LineColumnQuery(-int.MaxValue, null), query);
	}

	[TestMethod]
	[DataRow(null)]
	[DataRow("")]
	[DataRow("   ")]
	[DataRow("abc")]
	[DataRow("12x")]
	[DataRow("1:2:3")]
	[DataRow("1,2,3")]
	[DataRow("1:2#3")]
	[DataRow(":5")]
	[DataRow(",5")]
	[DataRow("#5")]
	[DataRow("12:x")]
	[DataRow("+3")]
	[DataRow("-")]
	[DataRow("- 3")]
	[DataRow("--3")]
	[DataRow("3:-1")]
	[DataRow("1.5")]
	[DataRow("1 2")]
	public void TryParse_TextThatIsNoPosition_ReturnsFalse(string? text)
	{
		Assert.IsFalse(LineColumnQuery.TryParse(text, out LineColumnQuery query));
		Assert.AreEqual(default, query);
	}

	[TestMethod]
	[DataRow(1, 10, 1)]
	[DataRow(7, 10, 7)]
	[DataRow(10, 10, 10)]
	[DataRow(11, 10, 10)]
	[DataRow(int.MaxValue, 10, 10)]
	[DataRow(0, 10, 1)]
	[DataRow(-1, 10, 10)]
	[DataRow(-3, 10, 8)]
	[DataRow(-10, 10, 1)]
	[DataRow(-11, 10, 1)]
	[DataRow(-int.MaxValue, 10, 1)]
	[DataRow(-1, int.MaxValue, int.MaxValue)]
	[DataRow(5, 0, 1)]
	[DataRow(-5, 0, 1)]
	public void ResolveLine_CountsANegativeLineFromTheEndAndClampsToTheDocument(int lineNumber, int lineCount, int expected)
	{
		Assert.AreEqual(expected, LineColumnQuery.ResolveLine(lineNumber, lineCount));
		Assert.AreEqual(expected, new LineColumnQuery(lineNumber, ColumnNumber: 3).ResolveLine(lineCount), "The instance member applies the same rule to its own line.");
	}
}
