namespace Nickelony.Toolkit.LocalPaths.Tests;

/// <summary>
/// Covers the final path of a path through what only Windows has: a junction, which needs no privilege to create, the
/// extended-length and UNC spellings, a drive that does not exist and the casing of the disk.
/// </summary>
[TestClass]
[OSCondition(OperatingSystems.Windows)]
public sealed class LocalPathFinalPathWindowsTests
{
	private static readonly LocalPathComparisonPolicy s_policy = LocalPathComparisonPolicy.CaseInsensitive;

	[TestMethod]
	public void TryGetFinalPath_OfAFileBelowAJunction_ReturnsThePathInTheTarget()
	{
		using var folder = new LinkedFolder();

		string target = folder.CreateFolder("target");
		folder.CreateFile("target", "sub", "real.txt");
		string junction = folder.CreateJunction(folder.PathOf("junction"), target);

		Assert.IsTrue(LocalPath.TryGetFinalPath(Path.Combine(junction, "sub", "real.txt"), out string finalPath));
		Assert.AreEqual(Path.Combine(folder.FinalRoot, "target", "sub", "real.txt"), finalPath);
	}

	[TestMethod]
	public void TryGetFinalPath_OfAFileThatDoesNotExistYetBelowAJunction_ReturnsThePathInTheTarget()
	{
		using var folder = new LinkedFolder();

		string target = folder.CreateFolder("target");
		string junction = folder.CreateJunction(folder.PathOf("junction"), target);

		Assert.IsTrue(LocalPath.TryGetFinalPath(Path.Combine(junction, "new", "file.txt"), out string finalPath));
		Assert.AreEqual(Path.Combine(folder.FinalRoot, "target", "new", "file.txt"), finalPath);
	}

	[TestMethod]
	public void TryGetFinalPath_OfAChainOfAJunctionAndASymbolicLink_ReturnsThePathInTheFinalTarget()
	{
		using var folder = new LinkedFolder();

		string target = folder.CreateFolder("target");
		folder.CreateFile("target", "real.txt");
		string junction = folder.CreateJunction(folder.PathOf("junction"), target);
		string symbolic = folder.CreateFolderSymbolicLink(folder.PathOf("symbolic"), junction);

		Assert.IsTrue(LocalPath.TryGetFinalPath(Path.Combine(symbolic, "real.txt"), out string finalPath));
		Assert.AreEqual(Path.Combine(folder.FinalRoot, "target", "real.txt"), finalPath);
	}

	[TestMethod]
	public void TryGetFinalPath_OfAChainOfJunctions_ReturnsThePathInTheFinalTarget()
	{
		using var folder = new LinkedFolder();

		string target = folder.CreateFolder("target");
		folder.CreateFile("target", "real.txt");
		string second = folder.CreateJunction(folder.PathOf("second"), target);
		string first = folder.CreateJunction(folder.PathOf("first"), second);

		Assert.IsTrue(LocalPath.TryGetFinalPath(Path.Combine(first, "real.txt"), out string finalPath));
		Assert.AreEqual(Path.Combine(folder.FinalRoot, "target", "real.txt"), finalPath);
	}

	[TestMethod]
	public void TryGetFinalPath_OfAJunctionWhoseTargetWasDeleted_ReturnsFalse()
	{
		using var folder = new LinkedFolder();

		string target = folder.CreateFolder("target");
		string junction = folder.CreateJunction(folder.PathOf("junction"), target);

		Directory.Delete(target);

		Assert.IsFalse(LocalPath.TryGetFinalPath(junction, out _));
		Assert.IsFalse(LocalPath.TryGetFinalPath(Path.Combine(junction, "file.txt"), out _));
	}

	[TestMethod]
	public void IsFolderOrDescendantThroughLinks_OfAJunctionInsideThatLeadsOutside_IsFalse()
	{
		using var folder = new LinkedFolder();

		string inside = folder.CreateFolder("inside");
		string outside = folder.CreateFolder("outside");
		folder.CreateFile("outside", "secret.txt");
		string junction = folder.CreateJunction(Path.Combine(inside, "junction"), outside);

		Assert.IsTrue(
			LocalPath.IsFolderOrDescendant(Path.Combine(junction, "secret.txt"), inside, s_policy),
			"The text of the path says it is inside."
		);
		Assert.IsFalse(LocalPath.IsFolderOrDescendantThroughLinks(Path.Combine(junction, "secret.txt"), inside, s_policy));
		Assert.IsFalse(LocalPath.IsFolderOrDescendantThroughLinks(Path.Combine(junction, "not-yet.txt"), inside, s_policy));
	}

	[TestMethod]
	public void IsFolderOrDescendantThroughLinks_WhenTheFolderIsAJunction_HoldsItsFiles()
	{
		using var folder = new LinkedFolder();

		string real = folder.CreateFolder("real");
		folder.CreateFile("real", "a.txt");
		string junction = folder.CreateJunction(folder.PathOf("junction"), real);

		Assert.IsTrue(LocalPath.IsFolderOrDescendantThroughLinks(Path.Combine(junction, "a.txt"), junction, s_policy));
		Assert.IsTrue(LocalPath.IsFolderOrDescendantThroughLinks(Path.Combine(real, "a.txt"), junction, s_policy));
	}

	[TestMethod]
	public void IsFolderOrDescendantThroughLinks_OfAJunctionWhoseTargetWasDeleted_IsFalse()
	{
		using var folder = new LinkedFolder();

		string inside = folder.CreateFolder("inside");
		string target = folder.CreateFolder("target");
		string junction = folder.CreateJunction(Path.Combine(inside, "junction"), target);

		Directory.Delete(target);

		Assert.IsFalse(LocalPath.IsFolderOrDescendantThroughLinks(Path.Combine(junction, "file.txt"), inside, s_policy));
	}

	[TestMethod]
	public void TryGetFinalPath_OfAnExtendedLengthPath_ReturnsTheStandardPath()
	{
		using var folder = new LinkedFolder();

		string file = folder.CreateFile("a.txt");

		Assert.IsTrue(LocalPath.TryGetFinalPath(@"\\?\" + file, out string finalPath));
		Assert.AreEqual(Path.Combine(folder.FinalRoot, "a.txt"), finalPath);
	}

	[TestMethod]
	public void TryGetFinalPath_OfAnExtendedLengthPathBelowAJunction_ReturnsThePathInTheTarget()
	{
		using var folder = new LinkedFolder();

		string target = folder.CreateFolder("target");
		folder.CreateFile("target", "a.txt");
		string junction = folder.CreateJunction(folder.PathOf("junction"), target);

		Assert.IsTrue(LocalPath.TryGetFinalPath(@"\\?\" + Path.Combine(junction, "a.txt"), out string finalPath));
		Assert.AreEqual(Path.Combine(folder.FinalRoot, "target", "a.txt"), finalPath);
	}

	[TestMethod]
	public void TryGetFinalPath_OfAPathBeyondTheClassicLengthLimit_ReturnsThePath()
	{
		using var folder = new LinkedFolder();

		string deep = folder.Root;

		for (int i = 0; i < 6; i++)
			deep = Path.Combine(deep, new string((char)('a' + i), 60));

		string file = Path.Combine(deep, "file.txt");

		Directory.CreateDirectory(deep);
		File.WriteAllText(file, "content");

		Assert.IsGreaterThan(260, file.Length);

		Assert.IsTrue(LocalPath.TryGetFinalPath(file, out string finalPath));
		Assert.AreEqual(Path.Combine(folder.FinalRoot, Path.GetRelativePath(folder.Root, file)), finalPath);
	}

	[TestMethod]
	public void TryGetFinalPath_OfAnAdministrativeSharePath_ReturnsTheUncPath()
	{
		using var folder = new LinkedFolder();

		string file = folder.CreateFile("a.txt");
		string share = $@"\\localhost\{file[0]}${file[2..]}";

		if (!File.Exists(share))
			Assert.Inconclusive("The administrative share of the drive cannot be opened in this session.");

		Assert.IsTrue(LocalPath.TryGetFinalPath(share, out string finalPath));
		Assert.IsTrue(finalPath.StartsWith(@"\\localhost\", StringComparison.OrdinalIgnoreCase), finalPath);
		Assert.IsTrue(finalPath.EndsWith(@"\a.txt", StringComparison.OrdinalIgnoreCase), finalPath);

		string extended = @"\\?\UNC\" + share[2..];

		Assert.IsTrue(LocalPath.TryGetFinalPath(extended, out string fromExtended));
		Assert.AreEqual(finalPath, fromExtended, "The extended-length UNC spelling is the same file.");
	}

	[TestMethod]
	public void TryGetFinalPath_OfAPathSpelledInAnotherCase_ReturnsTheCasingOfTheDisk()
	{
		using var folder = new LinkedFolder();

		string file = folder.CreateFile("MixedCase", "File.txt");

		Assert.IsTrue(LocalPath.TryGetFinalPath(file.ToUpperInvariant(), out string finalPath));
		Assert.AreEqual(Path.Combine(folder.FinalRoot, "MixedCase", "File.txt"), finalPath);
	}

	[TestMethod]
	public void TryGetFinalPath_OfADriveThatDoesNotExist_ReturnsFalse()
	{
		char? free = Enumerable
			.Range('A', 26)
			.Select(letter => (char)letter)
			.Cast<char?>()
			.FirstOrDefault(letter => !Directory.Exists(letter + @":\"));

		if (free is null)
			Assert.Inconclusive("Every drive letter is in use.");

		Assert.IsFalse(LocalPath.TryGetFinalPath(free + @":\folder\file.txt", out string finalPath));
		Assert.AreEqual(string.Empty, finalPath);
	}
}
