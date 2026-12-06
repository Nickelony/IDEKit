using Nickelony.Toolkit.TextFiles;

namespace Nickelony.Toolkit.EditorConfig.Tests;

[TestClass]
public sealed class EditorConfigSettingsTests
{
	[TestMethod]
	[DataRow(LineTerminator.CrLf, DisplayName = "CrLf")]
	[DataRow(LineTerminator.Lf, DisplayName = "Lf")]
	[DataRow(LineTerminator.Cr, DisplayName = "Cr")]
	public void EndOfLine_OfATerminator_IsStored(LineTerminator terminator) =>
		Assert.AreEqual(terminator, new EditorConfigSettings { EndOfLine = terminator }.EndOfLine);

	[TestMethod]
	public void EndOfLine_Null_MeansNoFileSetsIt()
	{
		Assert.IsNull(new EditorConfigSettings { EndOfLine = null }.EndOfLine);
		Assert.IsNull(EditorConfigSettings.Empty.EndOfLine);
	}

	[TestMethod]
	public void EndOfLine_ChangedByAWithExpression_IsTheNewTerminator()
	{
		EditorConfigSettings settings = new() { EndOfLine = LineTerminator.Lf };

		Assert.AreEqual(LineTerminator.Cr, (settings with { EndOfLine = LineTerminator.Cr }).EndOfLine);
		Assert.AreEqual(LineTerminator.Lf, settings.EndOfLine);
	}

	[TestMethod]
	public void EndOfLine_IsTheOneTypeThatNamesATerminatorToWrite_SoAStyleThatNamesNoneCannotBeSet()
	{
		// The property takes a LineTerminator, which has no member for a mixed text or a text without a terminator.
		Assert.AreEqual(3, Enum.GetValues<LineTerminator>().Length);
		Assert.IsNull(LineTerminatorStyle.Mixed.ToTerminator());
		Assert.IsNull(LineTerminatorStyle.None.ToTerminator());
	}
}
