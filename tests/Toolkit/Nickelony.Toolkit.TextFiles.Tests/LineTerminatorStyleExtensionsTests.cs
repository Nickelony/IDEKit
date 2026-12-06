namespace Nickelony.Toolkit.TextFiles.Tests;

[TestClass]
public sealed class LineTerminatorStyleExtensionsTests
{
	[TestMethod]
	[DataRow(LineTerminatorStyle.Lf, "LF")]
	[DataRow(LineTerminatorStyle.CrLf, "CRLF")]
	[DataRow(LineTerminatorStyle.Cr, "CR")]
	[DataRow(LineTerminatorStyle.Mixed, "Mixed")]
	public void GetDisplayName_OfAStyle_IsItsLabel(LineTerminatorStyle style, string expected) => Assert.AreEqual(expected, style.GetDisplayName());

	[TestMethod]
	public void GetDisplayName_OfNone_IsTheLabelOfTheTerminatorThatAnEditorInsertsForTheFirstNewLine()
	{
		LineTerminatorStyle platform = Environment.NewLine == "\r\n" ? LineTerminatorStyle.CrLf : LineTerminatorStyle.Lf;
		Assert.AreEqual(platform.GetDisplayName(), LineTerminatorStyle.None.GetDisplayName());
	}

	[TestMethod]
	public void GetDisplayName_OfAnUndefinedStyle_Throws() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ((LineTerminatorStyle)42).GetDisplayName());

	[TestMethod]
	[DataRow(LineTerminatorStyle.CrLf, LineTerminator.CrLf)]
	[DataRow(LineTerminatorStyle.Lf, LineTerminator.Lf)]
	[DataRow(LineTerminatorStyle.Cr, LineTerminator.Cr)]
	public void ToTerminator_OfAStyleThatNamesOne_IsThatTerminator(LineTerminatorStyle style, LineTerminator expected) =>
		Assert.AreEqual(expected, style.ToTerminator());

	[TestMethod]
	[DataRow(LineTerminatorStyle.Mixed)]
	[DataRow(LineTerminatorStyle.None)]
	public void ToTerminator_OfAStyleThatNamesNone_IsNull(LineTerminatorStyle style) => Assert.IsNull(style.ToTerminator());

	[TestMethod]
	public void ToTerminator_OfAnUndefinedStyle_Throws() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ((LineTerminatorStyle)42).ToTerminator());

	[TestMethod]
	public void ToTerminator_OfTheDetectedStyleOfATerminatorText_RoundTripsThroughGetText()
	{
		foreach (LineTerminator terminator in Enum.GetValues<LineTerminator>())
		{
			LineTerminatorStyle detected = LineTerminatorDetector.Detect(LineTerminatorOperations.GetText(terminator));

			Assert.AreEqual(terminator, detected.ToTerminator());
		}
	}

	[TestMethod]
	public void GetDisplayName_OfEveryDefinedStyle_IsNotBlank()
	{
		foreach (LineTerminatorStyle style in Enum.GetValues<LineTerminatorStyle>())
			Assert.IsFalse(string.IsNullOrWhiteSpace(style.GetDisplayName()), style.ToString());
	}
}
