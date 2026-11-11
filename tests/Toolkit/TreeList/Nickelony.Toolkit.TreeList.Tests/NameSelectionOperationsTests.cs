namespace Nickelony.Toolkit.TreeList.Tests;

[TestClass]
public sealed class NameSelectionOperationsTests
{
	[TestMethod]
	[DataRow("a.txt", false, NameSelectionMode.Stem, 0, 1)]
	[DataRow("a.txt", false, NameSelectionMode.All, 0, 5)]
	[DataRow("a.txt", false, NameSelectionMode.Extension, 2, 3)]
	[DataRow("a.b.c", false, NameSelectionMode.Stem, 0, 3)]
	[DataRow("a.b.c", false, NameSelectionMode.Extension, 4, 1)]
	[DataRow(".gitignore", false, NameSelectionMode.Stem, 0, 10)]
	[DataRow("README", false, NameSelectionMode.Extension, 0, 6)]
	[DataRow("trailing.", false, NameSelectionMode.Stem, 0, 9)]
	[DataRow("folder.d", true, NameSelectionMode.Stem, 0, 8)]
	[DataRow("", false, NameSelectionMode.Stem, 0, 0)]
	public void GetRange_SelectsTheRequestedPartOfTheName(string name, bool isContainer, NameSelectionMode mode, int start, int length)
	{
		NameSelectionRange range = NameSelectionOperations.GetRange(name, isContainer, mode);
		Assert.AreEqual(new NameSelectionRange(start, length), range);
	}

	[TestMethod]
	public void Next_CyclesTheStemTheWholeNameAndTheExtension()
	{
		Assert.AreEqual(NameSelectionMode.All, NameSelectionOperations.Next(NameSelectionMode.Stem));
		Assert.AreEqual(NameSelectionMode.Extension, NameSelectionOperations.Next(NameSelectionMode.All));
		Assert.AreEqual(NameSelectionMode.Stem, NameSelectionOperations.Next(NameSelectionMode.Extension));
	}

	[TestMethod]
	public void GetRange_OfNull_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => NameSelectionOperations.GetRange(null!, false, NameSelectionMode.Stem));
}
