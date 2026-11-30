using Nickelony.Toolkit.TextFiles;

namespace Nickelony.Toolkit.EditorConfig.Tests;

[TestClass]
public sealed class EditorConfigSettingsTests
{
	[TestMethod]
	[DataRow(LineTerminatorStyle.CrLf, DisplayName = "CrLf")]
	[DataRow(LineTerminatorStyle.Lf, DisplayName = "Lf")]
	[DataRow(LineTerminatorStyle.Cr, DisplayName = "Cr")]
	public void EndOfLine_OfASingleTerminator_IsStored(LineTerminatorStyle style) =>
		Assert.AreEqual(style, new EditorConfigSettings { EndOfLine = style }.EndOfLine);

	[TestMethod]
	public void EndOfLine_Null_MeansNoFileSetsIt()
	{
		Assert.IsNull(new EditorConfigSettings { EndOfLine = null }.EndOfLine);
		Assert.IsNull(EditorConfigSettings.Empty.EndOfLine);
	}

	[TestMethod]
	[DataRow(LineTerminatorStyle.Mixed, DisplayName = "Mixed")]
	[DataRow(LineTerminatorStyle.None, DisplayName = "None")]
	[DataRow((LineTerminatorStyle)99, DisplayName = "Undefined")]
	public void EndOfLine_OfNoSingleTerminator_Throws(LineTerminatorStyle style)
	{
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => new EditorConfigSettings { EndOfLine = style });
		Assert.AreEqual("value", exception.ParamName);
	}

	[TestMethod]
	public void EndOfLine_ChangedByAWithExpression_IsCheckedToo()
	{
		EditorConfigSettings settings = new() { EndOfLine = LineTerminatorStyle.Lf };

		Assert.AreEqual(LineTerminatorStyle.Cr, (settings with { EndOfLine = LineTerminatorStyle.Cr }).EndOfLine);

		Assert.ThrowsExactly<ArgumentException>(() => settings with { EndOfLine = LineTerminatorStyle.Mixed });
	}
}
