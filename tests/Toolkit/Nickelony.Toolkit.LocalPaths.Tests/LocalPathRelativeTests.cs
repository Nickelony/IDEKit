namespace Nickelony.Toolkit.LocalPaths.Tests;

/// <summary>
/// Covers the part of a path below a directory, in its native and slash forms, and the move of a path
/// onto another directory.
/// </summary>
[TestClass]
public sealed class LocalPathRelativeTests
{
	private static readonly string s_directory = LocalPath.Normalize(Path.Combine(Path.GetTempPath(), "relative-path", "source"));

	[TestMethod]
	public void TryGetRelativePath_ADescendant_YieldsThePathBelowTheFolderWithNativeSeparators()
	{
		string path = Path.Combine(s_directory, "sub", "a.txt");

		Assert.IsTrue(
			LocalPath.TryGetRelativePath(
				normalizedPath: path,
				normalizedFolder: s_directory,
				pathComparison: LocalPathComparisonPolicy.CaseSensitive,
				relativePath: out string relative
			)
		);

		Assert.AreEqual(Path.Combine("sub", "a.txt"), relative);
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void TryGetRelativePath_TheFolderItself_YieldsAnEmptyPath(bool ignoreCase)
	{
		Assert.IsTrue(
			LocalPath.TryGetRelativePath(
				normalizedPath: s_directory,
				normalizedFolder: s_directory,
				pathComparison: new LocalPathComparisonPolicy(ignoreCase),
				relativePath: out string relative
			)
		);

		Assert.AreEqual(string.Empty, relative);
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void TryGetRelativePath_ASiblingThatSharesTheNamePrefix_IsNotBelowTheFolder(bool ignoreCase)
	{
		string sibling = Path.Combine(s_directory + "-copy", "a.txt");

		Assert.IsFalse(
			LocalPath.TryGetRelativePath(
				normalizedPath: sibling,
				normalizedFolder: s_directory,
				pathComparison: new LocalPathComparisonPolicy(ignoreCase),
				relativePath: out string relative
			)
		);

		Assert.AreEqual(string.Empty, relative);
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void TryGetRelativePath_APathOutsideTheFolder_IsNotBelowIt(bool ignoreCase)
	{
		string outside = LocalPath.Normalize(Path.Combine(path1: Path.GetTempPath(), path2: "relative-path", path3: "other", path4: "a.txt"));

		Assert.IsFalse(
			LocalPath.TryGetRelativePath(
				normalizedPath: outside,
				normalizedFolder: s_directory,
				pathComparison: new LocalPathComparisonPolicy(ignoreCase),
				relativePath: out string relative
			)
		);

		Assert.AreEqual(string.Empty, relative);
	}

	[TestMethod]
	[DataRow(true, true)]
	[DataRow(false, false)]
	public void TryGetRelativePath_AFolderSpelledInAnotherCase_FollowsThePolicy(bool ignoreCase, bool isBelow)
	{
		string path = Path.Combine(s_directory.ToUpperInvariant(), "A.txt");

		Assert.AreEqual(
			isBelow,

			LocalPath.TryGetRelativePath(
				normalizedPath: path,
				normalizedFolder: s_directory,
				pathComparison: new LocalPathComparisonPolicy(ignoreCase),
				relativePath: out string relative
			)
		);

		Assert.AreEqual(isBelow ? "A.txt" : string.Empty, relative);
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void TryGetRelativePath_ADriveRoot_KeepsTheFirstCharacterOfTheRemainder(bool ignoreCase)
	{
		string driveRoot = Path.GetPathRoot(s_directory)!;
		string path = Path.Combine(driveRoot, "relative-path", "a.txt");

		Assert.IsTrue(
			LocalPath.TryGetRelativePath(
				normalizedPath: path,
				normalizedFolder: driveRoot,
				pathComparison: new LocalPathComparisonPolicy(ignoreCase),
				relativePath: out string relative
			)
		);

		Assert.AreEqual(Path.Combine("relative-path", "a.txt"), relative);
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void TryGetRelativePath_AFolderWithATrailingSeparator_DropsTheSeparatorFromTheRemainder(bool ignoreCase)
	{
		string directory = s_directory + Path.DirectorySeparatorChar;
		string path = Path.Combine(s_directory, "sub", "a.txt");

		var policy = new LocalPathComparisonPolicy(ignoreCase);

		Assert.IsTrue(
			LocalPath.TryGetRelativePath(normalizedPath: path, normalizedFolder: directory, pathComparison: policy, relativePath: out string relative)
		);

		Assert.AreEqual(Path.Combine("sub", "a.txt"), relative);

		Assert.IsTrue(
			LocalPath.TryGetRelativePath(normalizedPath: directory, normalizedFolder: directory, pathComparison: policy, relativePath: out relative)
		);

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

		Assert.IsTrue(
			LocalPath.TryGetRelativePath(
				normalizedPath: LocalPath.Normalize(@"\\server\share\sub\a.txt"),
				normalizedFolder: share,
				pathComparison: policy,
				relativePath: out string relative
			)
		);

		Assert.AreEqual(@"sub\a.txt", relative);

		Assert.IsTrue(LocalPath.TryGetRelativePath(normalizedPath: share, normalizedFolder: share, pathComparison: policy, relativePath: out relative));
		Assert.AreEqual(string.Empty, relative);

		Assert.IsFalse(
			LocalPath.TryGetRelativePath(
				normalizedPath: LocalPath.Normalize(@"\\server\share2\a.txt"),
				normalizedFolder: share,
				pathComparison: policy,
				relativePath: out _
			)
		);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void TryGetRelativePath_AFolderThatDiffersOnlyInCaseOnAShare_FollowsThePolicy()
	{
		string share = LocalPath.Normalize(@"\\server\share");
		string path = LocalPath.Normalize(@"\\SERVER\SHARE\a.txt");

		Assert.IsTrue(
			LocalPath.TryGetRelativePath(
				normalizedPath: path,
				normalizedFolder: share,
				pathComparison: LocalPathComparisonPolicy.CaseInsensitive,
				relativePath: out string relative
			)
		);

		Assert.AreEqual("a.txt", relative);

		Assert.IsFalse(
			LocalPath.TryGetRelativePath(
				normalizedPath: path,
				normalizedFolder: share,
				pathComparison: LocalPathComparisonPolicy.CaseSensitive,
				relativePath: out _
			)
		);
	}

	[TestMethod]
	public void TryGetRelativePath_NullArguments_ThrowArgumentNullException()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() =>
			LocalPath.TryGetRelativePath(
				normalizedPath: null!,
				normalizedFolder: s_directory,
				pathComparison: LocalPathComparisonPolicy.CaseSensitive,
				relativePath: out _
			)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			LocalPath.TryGetRelativePath(
				normalizedPath: s_directory,
				normalizedFolder: null!,
				pathComparison: LocalPathComparisonPolicy.CaseSensitive,
				relativePath: out _
			)
		);
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void TryGetRelativePathWithSlashes_ADescendant_WritesEverySeparatorAsASlash(bool ignoreCase)
	{
		string path = Path.Combine(path1: s_directory, path2: "sub", path3: "deeper", path4: "a.txt");

		Assert.IsTrue(
			LocalPath.TryGetRelativePathWithSlashes(
				normalizedPath: path,
				normalizedFolder: s_directory,
				pathComparison: new LocalPathComparisonPolicy(ignoreCase),
				relativePath: out string relative
			)
		);

		Assert.AreEqual("sub/deeper/a.txt", relative);
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void TryGetRelativePathWithSlashes_TheFolderItself_YieldsAnEmptyPath(bool ignoreCase)
	{
		Assert.IsTrue(
			LocalPath.TryGetRelativePathWithSlashes(
				normalizedPath: s_directory,
				normalizedFolder: s_directory,
				pathComparison: new LocalPathComparisonPolicy(ignoreCase),
				relativePath: out string relative
			)
		);

		Assert.AreEqual(string.Empty, relative);
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void TryGetRelativePathWithSlashes_ASiblingThatSharesTheNamePrefix_IsNotBelowTheFolder(bool ignoreCase)
	{
		string sibling = Path.Combine(s_directory + "-copy", "a.txt");

		Assert.IsFalse(
			LocalPath.TryGetRelativePathWithSlashes(
				normalizedPath: sibling,
				normalizedFolder: s_directory,
				pathComparison: new LocalPathComparisonPolicy(ignoreCase),
				relativePath: out string relative
			)
		);

		Assert.AreEqual(string.Empty, relative);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void TryGetRelativePathWithSlashes_AShareRoot_YieldsTheSlashFormBelowTheShare()
	{
		string share = LocalPath.Normalize(@"\\server\share");
		string path = LocalPath.Normalize(@"\\server\share\sub\a.txt");

		Assert.IsTrue(
			LocalPath.TryGetRelativePathWithSlashes(
				normalizedPath: path,
				normalizedFolder: share,
				pathComparison: LocalPathComparisonPolicy.CaseInsensitive,
				relativePath: out string relative
			)
		);

		Assert.AreEqual("sub/a.txt", relative);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	public void TryGetRelativePathWithSlashes_ABackslashInAFileName_StaysPartOfTheName()
	{
		string path = Path.Combine(s_directory, "sub", @"a\b.txt");

		Assert.IsTrue(
			LocalPath.TryGetRelativePathWithSlashes(
				normalizedPath: path,
				normalizedFolder: s_directory,
				pathComparison: LocalPathComparisonPolicy.CaseSensitive,
				relativePath: out string relative
			)
		);

		Assert.AreEqual(@"sub/a\b.txt", relative);
	}

	[TestMethod]
	public void TryGetRelativePathWithSlashes_NullArguments_ThrowArgumentNullException()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() =>
			LocalPath.TryGetRelativePathWithSlashes(
				normalizedPath: null!,
				normalizedFolder: s_directory,
				pathComparison: LocalPathComparisonPolicy.CaseSensitive,
				relativePath: out _
			)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			LocalPath.TryGetRelativePathWithSlashes(
				normalizedPath: s_directory,
				normalizedFolder: null!,
				pathComparison: LocalPathComparisonPolicy.CaseSensitive,
				relativePath: out _
			)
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

			LocalPath.Rebase(
				normalizedPath: path,
				normalizedSourceFolder: s_directory,
				destinationFolder: destination,
				pathComparison: new LocalPathComparisonPolicy(ignoreCase)
			)
		);
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void Rebase_TheSourceFolderItself_YieldsTheDestination(bool ignoreCase)
	{
		string destination = Path.Combine(Path.GetTempPath(), "relative-path", "destination");

		Assert.AreEqual(
			destination,

			LocalPath.Rebase(
				normalizedPath: s_directory,
				normalizedSourceFolder: s_directory,
				destinationFolder: destination,
				pathComparison: new LocalPathComparisonPolicy(ignoreCase)
			)
		);
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void Rebase_ASiblingThatSharesTheNamePrefix_Throws(bool ignoreCase)
	{
		string sibling = Path.Combine(s_directory + "-copy", "a.txt");

		Assert.ThrowsExactly<ArgumentException>(() =>
			LocalPath.Rebase(
				normalizedPath: sibling,
				normalizedSourceFolder: s_directory,
				destinationFolder: Path.GetTempPath(),
				pathComparison: new LocalPathComparisonPolicy(ignoreCase)
			)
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
		{
			Assert.AreEqual(
				Path.Combine(destination, "A.txt"),
				LocalPath.Rebase(normalizedPath: path, normalizedSourceFolder: s_directory, destinationFolder: destination, pathComparison: policy)
			);
		}
		else
		{
			Assert.ThrowsExactly<ArgumentException>(() =>
				LocalPath.Rebase(normalizedPath: path, normalizedSourceFolder: s_directory, destinationFolder: destination, pathComparison: policy)
			);
		}
	}

	[TestMethod]
	public void Rebase_NullArguments_ThrowArgumentNullException()
	{
		LocalPathComparisonPolicy policy = LocalPathComparisonPolicy.CaseSensitive;

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			LocalPath.Rebase(normalizedPath: null!, normalizedSourceFolder: s_directory, destinationFolder: s_directory, pathComparison: policy)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			LocalPath.Rebase(normalizedPath: s_directory, normalizedSourceFolder: null!, destinationFolder: s_directory, pathComparison: policy)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			LocalPath.Rebase(normalizedPath: s_directory, normalizedSourceFolder: s_directory, destinationFolder: null!, pathComparison: policy)
		);
	}
}
