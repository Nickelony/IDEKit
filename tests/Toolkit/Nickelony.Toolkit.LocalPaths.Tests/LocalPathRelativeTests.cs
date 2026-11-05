namespace Nickelony.Toolkit.LocalPaths.Tests;

/// <summary>Covers the part of a path below a directory, in its native and slash forms, and the move of a path onto another directory.</summary>
[TestClass]
public sealed class LocalPathRelativeTests
{
	private static readonly string s_directory = LocalPath.Normalize(Path.Combine(Path.GetTempPath(), "relative-path", "source"));

	[TestMethod]
	public void TryGetRelativePath_ADescendant_YieldsThePathBelowTheDirectoryWithNativeSeparators()
	{
		string path = Path.Combine(s_directory, "sub", "a.txt");

		Assert.IsTrue(LocalPath.TryGetRelativePath(path, s_directory, LocalPathComparisonPolicy.CaseSensitive, out string relative));
		Assert.AreEqual(Path.Combine("sub", "a.txt"), relative);
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void TryGetRelativePath_TheDirectoryItself_YieldsAnEmptyPath(bool ignoreCase)
	{
		Assert.IsTrue(LocalPath.TryGetRelativePath(s_directory, s_directory, new LocalPathComparisonPolicy(ignoreCase), out string relative));
		Assert.AreEqual(string.Empty, relative);
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void TryGetRelativePath_ASiblingThatSharesTheNamePrefix_IsNotBelowTheDirectory(bool ignoreCase)
	{
		string sibling = Path.Combine(s_directory + "-copy", "a.txt");

		Assert.IsFalse(LocalPath.TryGetRelativePath(sibling, s_directory, new LocalPathComparisonPolicy(ignoreCase), out string relative));
		Assert.AreEqual(string.Empty, relative);
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void TryGetRelativePath_APathOutsideTheDirectory_IsNotBelowIt(bool ignoreCase)
	{
		string outside = LocalPath.Normalize(Path.Combine(Path.GetTempPath(), "relative-path", "other", "a.txt"));

		Assert.IsFalse(LocalPath.TryGetRelativePath(outside, s_directory, new LocalPathComparisonPolicy(ignoreCase), out string relative));
		Assert.AreEqual(string.Empty, relative);
	}

	[TestMethod]
	[DataRow(true, true)]
	[DataRow(false, false)]
	public void TryGetRelativePath_ADirectorySpelledInAnotherCase_FollowsThePolicy(bool ignoreCase, bool isBelow)
	{
		string path = Path.Combine(s_directory.ToUpperInvariant(), "A.txt");

		Assert.AreEqual(isBelow, LocalPath.TryGetRelativePath(path, s_directory, new LocalPathComparisonPolicy(ignoreCase), out string relative));
		Assert.AreEqual(isBelow ? "A.txt" : string.Empty, relative);
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void TryGetRelativePath_ADriveRoot_KeepsTheFirstCharacterOfTheRemainder(bool ignoreCase)
	{
		string driveRoot = Path.GetPathRoot(s_directory)!;
		string path = Path.Combine(driveRoot, "relative-path", "a.txt");

		Assert.IsTrue(LocalPath.TryGetRelativePath(path, driveRoot, new LocalPathComparisonPolicy(ignoreCase), out string relative));
		Assert.AreEqual(Path.Combine("relative-path", "a.txt"), relative);
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void TryGetRelativePath_ADirectoryWithATrailingSeparator_DropsTheSeparatorFromTheRemainder(bool ignoreCase)
	{
		string directory = s_directory + Path.DirectorySeparatorChar;
		string path = Path.Combine(s_directory, "sub", "a.txt");
		var policy = new LocalPathComparisonPolicy(ignoreCase);

		Assert.IsTrue(LocalPath.TryGetRelativePath(path, directory, policy, out string relative));
		Assert.AreEqual(Path.Combine("sub", "a.txt"), relative);
		Assert.IsTrue(LocalPath.TryGetRelativePath(directory, directory, policy, out relative));
		Assert.AreEqual(string.Empty, relative);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[DataRow(true)]
	[DataRow(false)]
	public void TryGetRelativePath_AShareRoot_YieldsThePathBelowTheShareButNotThatOfASiblingShare(bool ignoreCase)
	{
		string share = LocalPath.Normalize(@"\\server\share");
		var policy = new LocalPathComparisonPolicy(ignoreCase);

		Assert.IsTrue(LocalPath.TryGetRelativePath(LocalPath.Normalize(@"\\server\share\sub\a.txt"), share, policy, out string relative));
		Assert.AreEqual(@"sub\a.txt", relative);
		Assert.IsTrue(LocalPath.TryGetRelativePath(share, share, policy, out relative));
		Assert.AreEqual(string.Empty, relative);
		Assert.IsFalse(LocalPath.TryGetRelativePath(LocalPath.Normalize(@"\\server\share2\a.txt"), share, policy, out _));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void TryGetRelativePath_ADirectoryThatDiffersOnlyInCaseOnAShare_FollowsThePolicy()
	{
		string share = LocalPath.Normalize(@"\\server\share");
		string path = LocalPath.Normalize(@"\\SERVER\SHARE\a.txt");

		Assert.IsTrue(LocalPath.TryGetRelativePath(path, share, LocalPathComparisonPolicy.CaseInsensitive, out string relative));
		Assert.AreEqual("a.txt", relative);
		Assert.IsFalse(LocalPath.TryGetRelativePath(path, share, LocalPathComparisonPolicy.CaseSensitive, out _));
	}

	[TestMethod]
	public void TryGetRelativePath_NullArguments_ThrowArgumentNullException()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() =>
			LocalPath.TryGetRelativePath(null!, s_directory, LocalPathComparisonPolicy.CaseSensitive, out _)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			LocalPath.TryGetRelativePath(s_directory, null!, LocalPathComparisonPolicy.CaseSensitive, out _)
		);
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void TryGetRelativePathWithSlashes_ADescendant_WritesEverySeparatorAsASlash(bool ignoreCase)
	{
		string path = Path.Combine(s_directory, "sub", "deeper", "a.txt");

		Assert.IsTrue(LocalPath.TryGetRelativePathWithSlashes(path, s_directory, new LocalPathComparisonPolicy(ignoreCase), out string relative));
		Assert.AreEqual("sub/deeper/a.txt", relative);
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void TryGetRelativePathWithSlashes_TheDirectoryItself_YieldsAnEmptyPath(bool ignoreCase)
	{
		Assert.IsTrue(
			LocalPath.TryGetRelativePathWithSlashes(s_directory, s_directory, new LocalPathComparisonPolicy(ignoreCase), out string relative)
		);

		Assert.AreEqual(string.Empty, relative);
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void TryGetRelativePathWithSlashes_ASiblingThatSharesTheNamePrefix_IsNotBelowTheDirectory(bool ignoreCase)
	{
		string sibling = Path.Combine(s_directory + "-copy", "a.txt");

		Assert.IsFalse(
			LocalPath.TryGetRelativePathWithSlashes(sibling, s_directory, new LocalPathComparisonPolicy(ignoreCase), out string relative)
		);

		Assert.AreEqual(string.Empty, relative);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void TryGetRelativePathWithSlashes_AShareRoot_YieldsTheSlashFormBelowTheShare()
	{
		string share = LocalPath.Normalize(@"\\server\share");
		string path = LocalPath.Normalize(@"\\server\share\sub\a.txt");

		Assert.IsTrue(LocalPath.TryGetRelativePathWithSlashes(path, share, LocalPathComparisonPolicy.CaseInsensitive, out string relative));
		Assert.AreEqual("sub/a.txt", relative);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	public void TryGetRelativePathWithSlashes_ABackslashInAFileName_StaysPartOfTheName()
	{
		string path = Path.Combine(s_directory, "sub", @"a\b.txt");

		Assert.IsTrue(LocalPath.TryGetRelativePathWithSlashes(path, s_directory, LocalPathComparisonPolicy.CaseSensitive, out string relative));
		Assert.AreEqual(@"sub/a\b.txt", relative);
	}

	[TestMethod]
	public void TryGetRelativePathWithSlashes_NullArguments_ThrowArgumentNullException()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() =>
			LocalPath.TryGetRelativePathWithSlashes(null!, s_directory, LocalPathComparisonPolicy.CaseSensitive, out _)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			LocalPath.TryGetRelativePathWithSlashes(s_directory, null!, LocalPathComparisonPolicy.CaseSensitive, out _)
		);
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void Rebase_ADescendant_MovesItBelowTheDestination(bool ignoreCase)
	{
		string destination = Path.Combine(Path.GetTempPath(), "relative-path", "destination");
		string path = Path.Combine(s_directory, "sub", "a.txt");

		Assert.AreEqual(
			Path.Combine(destination, "sub", "a.txt"),
			LocalPath.Rebase(path, s_directory, destination, new LocalPathComparisonPolicy(ignoreCase))
		);
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void Rebase_TheSourceDirectoryItself_YieldsTheDestination(bool ignoreCase)
	{
		string destination = Path.Combine(Path.GetTempPath(), "relative-path", "destination");

		Assert.AreEqual(destination, LocalPath.Rebase(s_directory, s_directory, destination, new LocalPathComparisonPolicy(ignoreCase)));
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void Rebase_ASiblingThatSharesTheNamePrefix_Throws(bool ignoreCase)
	{
		string sibling = Path.Combine(s_directory + "-copy", "a.txt");

		Assert.ThrowsExactly<ArgumentException>(() =>
			LocalPath.Rebase(sibling, s_directory, Path.GetTempPath(), new LocalPathComparisonPolicy(ignoreCase))
		);
	}

	[TestMethod]
	[DataRow(true, true)]
	[DataRow(false, false)]
	public void Rebase_ASourceSpelledInAnotherCase_FollowsThePolicy(bool ignoreCase, bool isBelow)
	{
		string destination = Path.Combine(Path.GetTempPath(), "relative-path", "destination");
		string path = Path.Combine(s_directory.ToUpperInvariant(), "A.txt");
		var policy = new LocalPathComparisonPolicy(ignoreCase);

		if (isBelow)
			Assert.AreEqual(Path.Combine(destination, "A.txt"), LocalPath.Rebase(path, s_directory, destination, policy));
		else
			Assert.ThrowsExactly<ArgumentException>(() => LocalPath.Rebase(path, s_directory, destination, policy));
	}

	[TestMethod]
	public void Rebase_NullArguments_ThrowArgumentNullException()
	{
		LocalPathComparisonPolicy policy = LocalPathComparisonPolicy.CaseSensitive;

		Assert.ThrowsExactly<ArgumentNullException>(() => LocalPath.Rebase(null!, s_directory, s_directory, policy));
		Assert.ThrowsExactly<ArgumentNullException>(() => LocalPath.Rebase(s_directory, null!, s_directory, policy));
		Assert.ThrowsExactly<ArgumentNullException>(() => LocalPath.Rebase(s_directory, s_directory, null!, policy));
	}
}
