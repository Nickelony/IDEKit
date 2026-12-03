namespace Nickelony.Toolkit.LocalPaths.Tests;

[TestClass]
public sealed class LocalPathTests
{
	private static readonly string s_directory = Path.Combine(Path.GetTempPath(), "LocalPathTests");

	private static DocumentIdentityPolicy IdentityPolicy(LocalPathComparisonPolicy defaultPathComparison) => new() { DefaultPathComparison = defaultPathComparison };

	[TestMethod]
	public void Normalize_FullyQualifiedPath_TrimsTheTrailingSeparatorAndUnifiesSeparators()
	{
		string expected = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.Combine(s_directory, "Folder")));
		string raw = Path.Combine(s_directory, "Folder").Replace('\\', '/') + "/";

		Assert.AreEqual(expected, LocalPath.Normalize(raw));
		Assert.AreEqual(expected, LocalPath.Normalize(expected + Path.DirectorySeparatorChar));
	}

	[TestMethod]
	public void Normalize_ResolvesDotSegments()
	{
		string path = Path.Combine(Path.Combine(s_directory, "a", ".."), "b");
		Assert.AreEqual(Path.Combine(Path.GetFullPath(s_directory), "b"), LocalPath.Normalize(path));
	}

	[TestMethod]
	public void Normalize_PreservesTheInputCasing()
	{
		string normalized = LocalPath.Normalize(Path.Combine(s_directory, "MiXed.Ext"));
		Assert.IsTrue(normalized.EndsWith("MiXed.Ext", StringComparison.Ordinal), normalized);
	}

	[TestMethod]
	[DataRow("file.ext")]
	[DataRow("dir/file.ext")]
	[DataRow("./file.ext")]
	[DataRow("../file.ext")]
	public void Normalize_RelativePath_ThrowsInsteadOfResolvingAgainstTheCurrentDirectory(string relativePath) =>
		Assert.ThrowsExactly<ArgumentException>(() => LocalPath.Normalize(relativePath));

	[TestMethod]
	public void Normalize_NullPath_ThrowsArgumentNullException() => Assert.ThrowsExactly<ArgumentNullException>(() => LocalPath.Normalize(null!));

	[TestMethod]
	[DataRow("")]
	[DataRow("   ")]
	public void Normalize_BlankPath_ThrowsArgumentExceptionThatNamesThePathAndSaysEmpty(string blankPath)
	{
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => LocalPath.Normalize(blankPath));

		Assert.AreEqual("path", exception.ParamName);
		Assert.Contains("must not be empty", exception.Message);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[DataRow(@"c:\a.lua:stream")]
	[DataRow(@"c:\a.lua::$DATA")]
	[DataRow(@"c:\folder\a:b:c")]
	[DataRow(@"c:/folder/a.lua:stream")]
	[DataRow(@"\\server\share\a.lua:stream")]
	[DataRow(@"\\?\c:\a.lua:stream")]
	public void Normalize_OnWindows_ForAStreamName_ThrowsNotSupportedException(string path) =>
		Assert.ThrowsExactly<NotSupportedException>(() => LocalPath.Normalize(path));

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[DataRow(@"c:\NUL")]
	[DataRow(@"c:\folder\NUL")]
	[DataRow(@"c:\folder\..\NUL")]
	[DataRow(@"\\.\NUL")]
	[DataRow(@"\\.\COM1")]
	[DataRow(@"\??\C:\a.lua")]
	[DataRow(@"\??\UNC\server\share\a.lua")]
	[DataRow(@"\??\GLOBALROOT\Device\Mup\server\share\a.lua")]
	public void Normalize_OnWindows_ForAPathInTheDeviceNamespace_ThrowsNotSupportedException(string path) =>
		Assert.ThrowsExactly<NotSupportedException>(() => LocalPath.Normalize(path));

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[DataRow(@"c:\a.lua", @"c:\a.lua")]
	[DataRow(@"c:/folder/a.lua", @"c:\folder\a.lua")]
	[DataRow(@"\\server\share\folder\a.lua", @"\\server\share\folder\a.lua")]
	[DataRow(@"\\?\c:\a.lua", @"c:\a.lua")]
	[DataRow(@"\\?\C:\folder\..\a.lua", @"C:\a.lua")]
	[DataRow(@"\\?\UNC\server\share\a.lua", @"\\server\share\a.lua")]
	public void Normalize_OnWindows_ForTheExtendedLengthFormsOfAFile_ReturnsTheStandardPath(string path, string expected) =>
		Assert.AreEqual(expected, LocalPath.Normalize(path));

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[DataRow(@"\\?\Volume{01234567-89ab-cdef-0123-456789abcdef}\a.lua")]
	[DataRow(@"\\?\GLOBALROOT\Device\HarddiskVolume1\a.lua")]
	public void Normalize_OnWindows_ForAVolumePathWithoutADriveOrShare_ThrowsNotSupportedException(string path) =>
		Assert.ThrowsExactly<NotSupportedException>(() => LocalPath.Normalize(path));

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[DataRow(@"c:\a.lua:stream")]
	[DataRow(@"c:\NUL")]
	public void TryNormalize_OnWindows_ForAStreamOrADevice_ReturnsFalse(string path)
	{
		Assert.IsFalse(LocalPath.TryNormalize(path, out string normalizedPath));
		Assert.AreEqual(string.Empty, normalizedPath);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	public void Normalize_OnUnix_TreatsAColonAsAnOrdinaryNameCharacter() =>
		Assert.AreEqual("/folder/a.lua:stream", LocalPath.Normalize("/folder/a.lua:stream"));

	[TestMethod]
	[DataRow(null)]
	[DataRow("")]
	[DataRow("   ")]
	[DataRow("file.ext")]
	[DataRow("dir/file.ext")]
	public void TryNormalize_BlankOrRelativePath_ReturnsFalseWithAnEmptyResult(string? path)
	{
		Assert.IsFalse(LocalPath.TryNormalize(path, out string normalizedPath));
		Assert.AreEqual(string.Empty, normalizedPath);
	}

	[TestMethod]
	public void TryNormalize_FullyQualifiedPath_ReturnsTheNormalizedPath()
	{
		string path = Path.Combine(s_directory, "Folder") + Path.DirectorySeparatorChar;

		Assert.IsTrue(LocalPath.TryNormalize(path, out string normalizedPath));
		Assert.AreEqual(LocalPath.Normalize(path), normalizedPath);
	}

	[TestMethod]
	public void NormalizeRoots_EmptyList_ModelsAFolderlessSession() => Assert.IsEmpty(LocalPath.NormalizeRoots([], new DocumentIdentityPolicy()));

	[TestMethod]
	public void NormalizeRoots_NormalizesEachRootAndKeepsCallerOrder()
	{
		string first = Path.Combine(s_directory, "Second") + Path.DirectorySeparatorChar;
		string second = Path.Combine(s_directory, "First");

		IReadOnlyList<string> rootFolderPaths = LocalPath.NormalizeRoots([first, second], new DocumentIdentityPolicy());

		Assert.AreSequenceEqual([LocalPath.Normalize(first), LocalPath.Normalize(second)], [.. rootFolderPaths]);
	}

	[TestMethod]
	public void NormalizeRoots_DuplicatesFollowTheIdentityPolicy()
	{
		string lower = Path.Combine(s_directory, "root");
		string upper = Path.Combine(s_directory, "ROOT");

		Assert.ThrowsExactly<ArgumentException>(() => LocalPath.NormalizeRoots([lower, upper], IdentityPolicy(LocalPathComparisonPolicy.CaseInsensitive)));
		Assert.HasCount(2, LocalPath.NormalizeRoots([lower, upper], IdentityPolicy(LocalPathComparisonPolicy.CaseSensitive)));
	}

	[TestMethod]
	public void NormalizeRoots_DuplicatesFollowTheVolumeThatHoldsTheRoots()
	{
		string volume = Path.Combine(s_directory, "volume");

		string insideLower = Path.Combine(volume, "root");
		string insideUpper = Path.Combine(volume, "ROOT");
		string outsideLower = Path.Combine(s_directory, "root");
		string outsideUpper = Path.Combine(s_directory, "ROOT");

		DocumentIdentityPolicy insensitiveWithASensitiveVolume = new()
		{
			DefaultPathComparison = LocalPathComparisonPolicy.CaseInsensitive,
			VolumePathComparisons = new Dictionary<string, LocalPathComparisonPolicy> { [volume] = LocalPathComparisonPolicy.CaseSensitive },
		};

		Assert.HasCount(2, LocalPath.NormalizeRoots([insideLower, insideUpper], insensitiveWithASensitiveVolume));
		Assert.ThrowsExactly<ArgumentException>(() => LocalPath.NormalizeRoots([outsideLower, outsideUpper], insensitiveWithASensitiveVolume));

		DocumentIdentityPolicy sensitiveWithAnInsensitiveVolume = new()
		{
			DefaultPathComparison = LocalPathComparisonPolicy.CaseSensitive,
			VolumePathComparisons = new Dictionary<string, LocalPathComparisonPolicy> { [volume] = LocalPathComparisonPolicy.CaseInsensitive },
		};

		Assert.ThrowsExactly<ArgumentException>(() => LocalPath.NormalizeRoots([insideLower, insideUpper], sensitiveWithAnInsensitiveVolume));
		Assert.HasCount(2, LocalPath.NormalizeRoots([outsideLower, outsideUpper], sensitiveWithAnInsensitiveVolume));
	}

	[TestMethod]
	public void NormalizeRoots_SpellingsOfOneRoot_AreDuplicatesUnderEveryPolicy()
	{
		string root = Path.Combine(s_directory, "root");

		Assert.ThrowsExactly<ArgumentException>(() =>
			LocalPath.NormalizeRoots([root, root + Path.DirectorySeparatorChar], IdentityPolicy(LocalPathComparisonPolicy.CaseSensitive))
		);
	}

	[TestMethod]
	public void NormalizeRoots_NullBlankOrRelativeEntry_ThrowsArgumentException()
	{
		DocumentIdentityPolicy policy = new();

		Assert.ThrowsExactly<ArgumentException>(() => LocalPath.NormalizeRoots([null!], policy));
		Assert.ThrowsExactly<ArgumentException>(() => LocalPath.NormalizeRoots(["  "], policy));
		Assert.ThrowsExactly<ArgumentException>(() => LocalPath.NormalizeRoots(["relative/root"], policy));
	}

	[TestMethod]
	public void NormalizeRoots_NullList_ThrowsArgumentNullException() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => LocalPath.NormalizeRoots(null!, new DocumentIdentityPolicy()));

	[TestMethod]
	public void NormalizeRoots_NullIdentityPolicy_ThrowsArgumentNullException() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => LocalPath.NormalizeRoots([s_directory], null!));

	[TestMethod]
	public void NormalizeRoots_InvalidArguments_NameTheCallersExpression()
	{
		DocumentIdentityPolicy policy = new();

		IReadOnlyList<string> rootFolders = ["relative/root"];
		IReadOnlyList<string> missingRootFolderPaths = null!;

		ArgumentException invalidEntry = Assert.ThrowsExactly<ArgumentException>(() => LocalPath.NormalizeRoots(rootFolders, policy));

		ArgumentNullException nullList = Assert.ThrowsExactly<ArgumentNullException>(() => LocalPath.NormalizeRoots(missingRootFolderPaths, policy));

		Assert.AreEqual("rootFolders", invalidEntry.ParamName);
		Assert.AreEqual("missingRootFolderPaths", nullList.ParamName);
	}

	[TestMethod]
	public void Normalize_RelativePath_NamesThePathParameter()
	{
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => LocalPath.Normalize("relative/file.ext"));
		Assert.AreEqual("path", exception.ParamName);
	}

	[TestMethod]
	[DataRow("Folder", "Folder", true)]
	[DataRow("Folder", "Folder/child.ext", true)]
	[DataRow("Folder", "Folder/sub/child.ext", true)]
	[DataRow("Folder/sub", "Folder/sub/child.ext", true)]
	[DataRow("Folder", "FolderSibling", false)]
	[DataRow("Folder", "FolderSibling/child.ext", false)]
	[DataRow("Folder/sub", "Folder", false)]
	[DataRow("Folder", "Other/child.ext", false)]
	public void IsFolderOrDescendant_UnderEitherPolicy_FollowsTheSeparatorBoundary(string directoryName, string pathName, bool expected)
	{
		string directory = LocalPath.Normalize(Path.Combine(s_directory, directoryName));
		string path = LocalPath.Normalize(Path.Combine(s_directory, pathName));

		Assert.AreEqual(expected, LocalPath.IsFolderOrDescendant(path, directory, LocalPathComparisonPolicy.CaseSensitive));
		Assert.AreEqual(expected, LocalPath.IsFolderOrDescendant(path, directory, LocalPathComparisonPolicy.CaseInsensitive));
	}

	[TestMethod]
	public void IsFolderOrDescendant_WhenOnlyTheCasingDiffers_FollowsThePolicy()
	{
		string directory = LocalPath.Normalize(Path.Combine(s_directory, "Folder"));
		string path = LocalPath.Normalize(Path.Combine(s_directory, "FOLDER", "child.ext"));
		string sameDirectory = LocalPath.Normalize(Path.Combine(s_directory, "FOLDER"));

		Assert.IsTrue(LocalPath.IsFolderOrDescendant(path, directory, LocalPathComparisonPolicy.CaseInsensitive));
		Assert.IsTrue(LocalPath.IsFolderOrDescendant(sameDirectory, directory, LocalPathComparisonPolicy.CaseInsensitive));
		Assert.IsFalse(LocalPath.IsFolderOrDescendant(path, directory, LocalPathComparisonPolicy.CaseSensitive));
		Assert.IsFalse(LocalPath.IsFolderOrDescendant(sameDirectory, directory, LocalPathComparisonPolicy.CaseSensitive));
	}

	[TestMethod]
	public void IsFolderOrDescendant_ForADriveRoot_ContainsEveryPathBeneathIt()
	{
		string root = OperatingSystem.IsWindows() ? @"C:\" : "/";
		string path = LocalPath.Normalize(root + "child.ext");

		Assert.IsTrue(LocalPath.IsFolderOrDescendant(path, root, LocalPathComparisonPolicy.ForCurrentPlatform));
		Assert.IsTrue(LocalPath.IsFolderOrDescendant(root, root, LocalPathComparisonPolicy.ForCurrentPlatform));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void IsFolderOrDescendant_ForAShareRoot_ContainsEveryPathBeneathItButNoSibling()
	{
		string share = LocalPath.Normalize(@"\\server\share");
		string child = LocalPath.Normalize(@"\\server\share\child.ext");
		string sibling = LocalPath.Normalize(@"\\server\share2\child.ext");

		Assert.IsTrue(LocalPath.IsFolderOrDescendant(child, share, LocalPathComparisonPolicy.CaseInsensitive));
		Assert.IsTrue(LocalPath.IsFolderOrDescendant(share, share, LocalPathComparisonPolicy.CaseInsensitive));
		Assert.IsFalse(LocalPath.IsFolderOrDescendant(sibling, share, LocalPathComparisonPolicy.CaseInsensitive));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void IsFolderOrDescendant_WhenTheBoundaryIsTheAlternateSeparator_DoesNotContinueTheFolder()
	{
		string directory = LocalPath.Normalize(Path.Combine(s_directory, "Folder"));

		// An unnormalized spelling is outside the contract; the rule matches the directory separator only.
		Assert.IsFalse(
			LocalPath.IsFolderOrDescendant(
				directory + Path.AltDirectorySeparatorChar + "child.ext",
				directory,
				LocalPathComparisonPolicy.CaseInsensitive
			)
		);
	}

	[TestMethod]
	public void IsFolderOrDescendant_NullArguments_ThrowArgumentNullException()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() =>
			LocalPath.IsFolderOrDescendant(null!, s_directory, LocalPathComparisonPolicy.CaseSensitive)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			LocalPath.IsFolderOrDescendant(s_directory, null!, LocalPathComparisonPolicy.CaseSensitive)
		);
	}
}
