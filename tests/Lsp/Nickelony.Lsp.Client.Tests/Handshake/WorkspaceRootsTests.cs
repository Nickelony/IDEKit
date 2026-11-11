using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Lsp.Client.Tests;

[TestClass]
public sealed class WorkspaceRootsTests
{
	[TestMethod]
	public void Create_NormalizesEachRootAndKeepsTheCallersOrder()
	{
		string rawPrimary = TestPaths.WithAlternateSeparators(TestPaths.Root);
		string rawSecondary = TestPaths.WithAlternateSeparators(TestPaths.SecondaryRoot);

		var roots = WorkspaceRoots.Create([rawPrimary, rawSecondary], TestPaths.Identity);

		string primary = LocalPath.Normalize(rawPrimary);
		string secondary = LocalPath.Normalize(rawSecondary);

		Assert.AreSequenceEqual([primary, secondary], roots.Paths);
		Assert.HasCount(2, roots.Folders);
		Assert.AreEqual(new WorkspaceFolder(FileUriConversion.FromPath(primary), "Workspace"), roots.Folders[0]);
		Assert.AreEqual(new WorkspaceFolder(FileUriConversion.FromPath(secondary), "Secondary"), roots.Folders[1]);
		Assert.AreEqual(primary + ", " + secondary, roots.DisplayText);
	}

	[TestMethod]
	public void Create_WithoutRoots_ModelsAFolderlessSession()
	{
		var roots = WorkspaceRoots.Create([], TestPaths.Identity);

		Assert.IsEmpty(roots.Paths);
		Assert.IsEmpty(roots.Folders);
		Assert.AreEqual(string.Empty, roots.DisplayText);
	}

	[TestMethod]
	public void Create_AcceptsNestedRoots()
	{
		var roots = WorkspaceRoots.Create([TestPaths.Root, Path.Combine(TestPaths.Root, "Nested")], TestPaths.Identity);

		Assert.HasCount(2, roots.Folders);
		Assert.AreEqual("Nested", roots.Folders[1].Name);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void Create_NamesAFilesystemRootByItself()
	{
		var roots = WorkspaceRoots.Create([@"C:\"], TestPaths.Identity);

		Assert.HasCount(1, roots.Folders);
		Assert.AreEqual(@"C:\", roots.Folders[0].Name);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	public void Create_NamesTheRootDirectoryByItself()
	{
		var roots = WorkspaceRoots.Create(["/"], TestPaths.Identity);

		Assert.HasCount(1, roots.Folders);
		Assert.AreEqual("/", roots.Folders[0].Name);
	}

	[TestMethod]
	public void Create_WithARelativeRoot_NamesTheParameter()
	{
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() =>
			WorkspaceRoots.Create(["relative/root"], TestPaths.Identity)
		);

		Assert.AreEqual("workspaceRootDirectoryPaths", exception.ParamName);
	}

	[TestMethod]
	public void Create_WithRootsThatNormalizeToTheSamePath_Throws()
	{
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() =>
			WorkspaceRoots.Create([TestPaths.Root, TestPaths.WithAlternateSeparators(TestPaths.Root)], TestPaths.Identity)
		);

		Assert.Contains("duplicate path", exception.Message);
	}

	[TestMethod]
	public void Create_WithRootsThatDifferOnlyByCase_KeepsBothUnderACaseSensitiveComparison()
	{
		string upper = Path.Combine(TestPaths.Root, "Docs");
		string lower = Path.Combine(TestPaths.Root, "docs");

		var roots = WorkspaceRoots.Create([upper, lower], new DocumentIdentityPolicy { FileDefault = LocalPathComparisonPolicy.CaseSensitive });

		Assert.AreSequenceEqual([LocalPath.Normalize(upper), LocalPath.Normalize(lower)], roots.Paths);
	}

	[TestMethod]
	public void Create_WithRootsThatDifferOnlyByCase_ThrowsUnderACaseInsensitiveComparison()
	{
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() =>
			WorkspaceRoots.Create(
				[Path.Combine(TestPaths.Root, "Docs"), Path.Combine(TestPaths.Root, "docs")],
				new DocumentIdentityPolicy { FileDefault = LocalPathComparisonPolicy.CaseInsensitive }
			)
		);

		Assert.Contains("duplicate path", exception.Message);
	}

	[TestMethod]
	public void Create_WithRootsThatDifferOnlyByCase_KeepsBothInsideACaseSensitiveVolume()
	{
		string volume = Path.Combine(TestPaths.Root, "sensitive");
		string upper = Path.Combine(volume, "Docs");
		string lower = Path.Combine(volume, "docs");

		var roots = WorkspaceRoots.Create([upper, lower], CaseInsensitiveHostWithASensitiveVolume(volume));

		Assert.AreSequenceEqual([LocalPath.Normalize(upper), LocalPath.Normalize(lower)], roots.Paths);
	}

	[TestMethod]
	public void Create_WithRootsThatDifferOnlyByCase_ThrowsOutsideTheCaseSensitiveVolume()
	{
		string volume = Path.Combine(TestPaths.Root, "sensitive");

		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() =>
			WorkspaceRoots.Create(
				[Path.Combine(TestPaths.Root, "Docs"), Path.Combine(TestPaths.Root, "docs")],
				CaseInsensitiveHostWithASensitiveVolume(volume)
			)
		);

		Assert.Contains("duplicate path", exception.Message);
	}

	[TestMethod]
	public void Create_WithTheSameRootTwice_ThrowsUnderAnyVolumeRule()
	{
		string volume = Path.Combine(TestPaths.Root, "sensitive");
		string root = Path.Combine(volume, "Docs");

		Assert.ThrowsExactly<ArgumentException>(() => WorkspaceRoots.Create([root, root], CaseInsensitiveHostWithASensitiveVolume(volume)));
	}

	private static DocumentIdentityPolicy CaseInsensitiveHostWithASensitiveVolume(string volume)
	{
		return new()
		{
			FileDefault = LocalPathComparisonPolicy.CaseInsensitive,
			Volumes = new Dictionary<string, LocalPathComparisonPolicy> { [volume] = LocalPathComparisonPolicy.CaseSensitive },
		};
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	public void Create_WithAWindowsDrivePath_ThrowsBecauseThePathIsRelative() =>
		Assert.ThrowsExactly<ArgumentException>(() => WorkspaceRoots.Create([@"C:\Projects\Workspace"], TestPaths.Identity));

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void Create_WithARootedPathWithoutADrive_ThrowsBecauseThePathIsNotFullyQualified() =>
		Assert.ThrowsExactly<ArgumentException>(() => WorkspaceRoots.Create(["/home/user/workspace"], TestPaths.Identity));
}
