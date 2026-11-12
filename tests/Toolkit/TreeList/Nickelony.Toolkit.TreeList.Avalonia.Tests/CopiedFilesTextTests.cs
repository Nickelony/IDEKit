namespace Nickelony.Toolkit.TreeList.Avalonia.Tests;

[TestClass]
public sealed class CopiedFilesTextTests
{
	[TestMethod]
	public void Format_OfACut_NamesTheWordAndOneFileUriForEachPath()
	{
		string first = Path.Combine(Path.GetTempPath(), "a b.txt");
		string second = Path.Combine(Path.GetTempPath(), "folder");

		string text = CopiedFilesText.Format([first, second], isCut: true);
		string[] lines = text.Split('\n');

		Assert.AreEqual("cut", lines[0]);
		Assert.AreEqual(new Uri(first).AbsoluteUri, lines[1]);
		Assert.AreEqual(new Uri(second).AbsoluteUri, lines[2]);
		Assert.Contains("a%20b.txt", lines[1]);
		Assert.HasCount(3, lines);
	}

	[TestMethod]
	public void Format_OfACopy_StartsWithCopy() =>
		Assert.StartsWith("copy\n", CopiedFilesText.Format([Path.Combine(Path.GetTempPath(), "a.txt")], isCut: false));

	[TestMethod]
	[DataRow("cut\nfile:///a", true)]
	[DataRow("cut\r\nfile:///a", true)]
	[DataRow("cut", true)]
	[DataRow("  cut \nfile:///a", true)]
	[DataRow("copy\nfile:///a", false)]
	[DataRow("Cut\nfile:///a", false)]
	[DataRow("file:///a\ncut", false)]
	[DataRow("", false)]
	public void IsCut_ReadsTheFirstLineOnly(string text, bool expected) => Assert.AreEqual(expected, CopiedFilesText.IsCut(text));

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void TheTextOfFormat_ReadsBackThroughIsCut(bool isCut) =>
		Assert.AreEqual(isCut, CopiedFilesText.IsCut(CopiedFilesText.Format([Path.Combine(Path.GetTempPath(), "a.txt")], isCut)));
}
