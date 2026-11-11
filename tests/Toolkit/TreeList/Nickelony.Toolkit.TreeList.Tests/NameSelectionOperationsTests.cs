namespace Nickelony.Toolkit.TreeList.Tests;

[TestClass]
public sealed class NameSelectionOperationsTests
{
	[TestMethod]
	[DataRow("a.txt", false, 0, 0, 1)]
	[DataRow("a.txt", false, 1, 0, 5)]
	[DataRow("a.txt", false, 2, 2, 3)]
	[DataRow("a.b.c", false, 0, 0, 3)]
	[DataRow("a.b.c", false, 2, 4, 1)]
	[DataRow(".gitignore", false, 0, 0, 10)]
	[DataRow("README", false, 2, 0, 6)]
	[DataRow("trailing.", false, 0, 0, 9)]
	[DataRow("folder.d", true, 0, 0, 8)]
	[DataRow("", false, 0, 0, 0)]
	public void GetRange_SelectsTheRequestedPartOfTheName(string name, bool isContainer, int mode, int start, int length)
	{
		NameSelectionRange range = NameSelectionOperations.GetRange(name, isContainer, (NameSelectionMode)mode);
		Assert.AreEqual(new NameSelectionRange(start, length), range);
	}

	[TestMethod]
	public void Next_CyclesTheStemTheWholeNameAndTheExtension()
	{
		Assert.AreEqual(NameSelectionMode.All, NameSelectionOperations.Next(NameSelectionMode.Stem));
		Assert.AreEqual(NameSelectionMode.Extension, NameSelectionOperations.Next(NameSelectionMode.All));
		Assert.AreEqual(NameSelectionMode.Stem, NameSelectionOperations.Next(NameSelectionMode.Extension));
	}
}
