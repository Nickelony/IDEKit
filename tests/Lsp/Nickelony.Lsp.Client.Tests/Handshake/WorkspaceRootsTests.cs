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

		var roots = WorkspaceRoots.Create([rawPrimary, rawSecondary], TestPaths.IdentityPolicy);

		string primary = LocalPath.Normalize(rawPrimary);
		string secondary = LocalPath.Normalize(rawSecondary);

		Assert.AreSequenceEqual([primary, secondary], roots.Paths);
		Assert.HasCount(2, roots.Folders);
		Assert.AreEqual(new WorkspaceFolder(FileUriConversion.FromPath(primary), "Workspace"), roots.Folders[0]);
		Assert.AreEqual(new WorkspaceFolder(FileUriConversion.FromPath(secondary), "Secondary"), roots.Folders[1]);
		Assert.AreEqual(primary + ", " + secondary, roots.WorkspaceRootFolderPathsDisplayText);
	}

	[TestMethod]
	public void Create_WithAFolderNameDelegate_NamesEachFolderByIt()
	{
		var roots = WorkspaceRoots.Create(
			[TestPaths.Root, TestPaths.SecondaryRoot],
			TestPaths.IdentityPolicy,
			getFolderName: static path => "project:" + Path.GetFileName(path)
		);

		Assert.AreSequenceEqual(["project:Workspace", "project:Secondary"], [.. roots.Folders.Select(static folder => folder.Name)]);

		roots.Add(Path.Combine(TestPaths.Root, "Added"));

		Assert.AreEqual("project:Added", roots.Folders[^1].Name);
	}

	[TestMethod]
	public void Create_WithAFolderNameDelegateThatReturnsABlankName_FallsBackToThePath()
	{
		var roots = WorkspaceRoots.Create([TestPaths.Root], TestPaths.IdentityPolicy, getFolderName: static _ => " ");
		Assert.AreEqual("Workspace", Assert.ContainsSingle(roots.Folders).Name);
	}

	[TestMethod]
	public void Add_AppendsTheRootAndPublishesTheNextVersion()
	{
		var roots = WorkspaceRoots.Create([TestPaths.Root], TestPaths.IdentityPolicy);
		WorkspaceFoldersSnapshot before = roots.Snapshot;

		WorkspaceFoldersChangedEventArgs? change = roots.Add(TestPaths.SecondaryRoot);

		Assert.IsNotNull(change);
		Assert.AreSequenceEqual([LocalPath.Normalize(TestPaths.SecondaryRoot)], [.. change.AddedRootFolderPaths]);
		Assert.IsEmpty(change.RemovedRootFolderPaths);
		Assert.AreSame(before, change.Previous);
		Assert.AreSame(roots.Snapshot, change.Snapshot);
		Assert.AreEqual(before.Version + 1, roots.Snapshot.Version);
		Assert.AreSequenceEqual([TestPaths.Root, TestPaths.SecondaryRoot], roots.Paths);
		Assert.AreEqual("Secondary", roots.Folders[1].Name);
		Assert.HasCount(1, before.RootFolderPaths);
	}

	[TestMethod]
	public void Add_ForARootThatTheIdentityTreatsAsHeld_ChangesNothing()
	{
		var roots = WorkspaceRoots.Create([TestPaths.Root], TestPaths.IdentityPolicy);

		Assert.IsNull(roots.Add(TestPaths.WithAlternateSeparators(TestPaths.Root)));
		Assert.AreEqual(0, roots.Snapshot.Version);
	}

	[TestMethod]
	public void Add_ForARootThatDiffersOnlyByCase_FollowsTheCaseRuleOfItsVolume()
	{
		string upper = Path.Combine(TestPaths.Root, "Data");
		string lower = Path.Combine(TestPaths.Root, "data");

		var insensitive = WorkspaceRoots.Create([upper], new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseInsensitive });
		var sensitive = WorkspaceRoots.Create([upper], new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseSensitive });

		Assert.IsNull(insensitive.Add(lower));
		Assert.IsNotNull(sensitive.Add(lower));
	}

	[TestMethod]
	public void Add_ForAnInvalidPath_Throws()
	{
		var roots = WorkspaceRoots.Create([TestPaths.Root], TestPaths.IdentityPolicy);

		Assert.ThrowsExactly<ArgumentException>(() => roots.Add(" "));
		Assert.ThrowsExactly<ArgumentException>(() => roots.Add("relative"));
	}

	[TestMethod]
	public void Remove_DropsTheRootAndItsFolderAndKeepsTheOthersInOrder()
	{
		var roots = WorkspaceRoots.Create([TestPaths.Root, TestPaths.SecondaryRoot, Path.Combine(TestPaths.Root, "Nested")], TestPaths.IdentityPolicy);

		WorkspaceFoldersChangedEventArgs? change = roots.Remove(TestPaths.WithAlternateSeparators(TestPaths.SecondaryRoot));

		Assert.IsNotNull(change);
		Assert.AreSequenceEqual([LocalPath.Normalize(TestPaths.SecondaryRoot)], [.. change.RemovedRootFolderPaths]);
		Assert.AreSequenceEqual([TestPaths.Root, Path.Combine(TestPaths.Root, "Nested")], roots.Paths);
		Assert.AreSequenceEqual(["Workspace", "Nested"], [.. roots.Folders.Select(static folder => folder.Name)]);
		Assert.AreEqual(1, roots.Snapshot.Version);
	}

	[TestMethod]
	public void Remove_ForARootTheSetDoesNotHold_ChangesNothing()
	{
		var roots = WorkspaceRoots.Create([TestPaths.Root], TestPaths.IdentityPolicy);

		Assert.IsNull(roots.Remove(TestPaths.SecondaryRoot));
		Assert.AreEqual(0, roots.Snapshot.Version);
	}

	[TestMethod]
	public void Difference_ListsTheFoldersByUriThatOnlyOneSnapshotHolds()
	{
		var roots = WorkspaceRoots.Create([TestPaths.Root], TestPaths.IdentityPolicy);
		WorkspaceFoldersSnapshot before = roots.Snapshot;

		roots.Add(TestPaths.SecondaryRoot);
		roots.Remove(TestPaths.Root);

		(IReadOnlyList<WorkspaceFolder> added, IReadOnlyList<WorkspaceFolder> removed) = WorkspaceRoots.Difference(before, roots.Snapshot);

		Assert.AreSequenceEqual(
			[FileUriConversion.FromPath(LocalPath.Normalize(TestPaths.SecondaryRoot))],
			[.. added.Select(static folder => folder.Uri)]
		);

		Assert.AreSequenceEqual([FileUriConversion.FromPath(LocalPath.Normalize(TestPaths.Root))], [.. removed.Select(static folder => folder.Uri)]);
	}

	[TestMethod]
	public void Create_WithoutRoots_ModelsAFolderlessSession()
	{
		var roots = WorkspaceRoots.Create([], TestPaths.IdentityPolicy);

		Assert.IsEmpty(roots.Paths);
		Assert.IsEmpty(roots.Folders);
		Assert.AreEqual(string.Empty, roots.WorkspaceRootFolderPathsDisplayText);
	}

	[TestMethod]
	public void Create_AcceptsNestedRoots()
	{
		var roots = WorkspaceRoots.Create([TestPaths.Root, Path.Combine(TestPaths.Root, "Nested")], TestPaths.IdentityPolicy);

		Assert.HasCount(2, roots.Folders);
		Assert.AreEqual("Nested", roots.Folders[1].Name);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void Create_NamesAFilesystemRootByItself()
	{
		var roots = WorkspaceRoots.Create([@"C:\"], TestPaths.IdentityPolicy);

		Assert.HasCount(1, roots.Folders);
		Assert.AreEqual(@"C:\", roots.Folders[0].Name);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	public void Create_NamesTheRootDirectoryByItself()
	{
		var roots = WorkspaceRoots.Create(["/"], TestPaths.IdentityPolicy);

		Assert.HasCount(1, roots.Folders);
		Assert.AreEqual("/", roots.Folders[0].Name);
	}

	[TestMethod]
	public void Create_WithARelativeRoot_NamesTheParameter()
	{
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => WorkspaceRoots.Create(["relative/root"], TestPaths.IdentityPolicy));
		Assert.AreEqual("workspaceRootFolderPaths", exception.ParamName);
	}

	[TestMethod]
	public void Create_WithRootsThatNormalizeToTheSamePath_Throws()
	{
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() =>
			WorkspaceRoots.Create([TestPaths.Root, TestPaths.WithAlternateSeparators(TestPaths.Root)], TestPaths.IdentityPolicy)
		);

		Assert.Contains("duplicate path", exception.Message);
	}

	[TestMethod]
	public void Create_WithRootsThatDifferOnlyByCase_KeepsBothUnderACaseSensitiveComparison()
	{
		string upper = Path.Combine(TestPaths.Root, "Docs");
		string lower = Path.Combine(TestPaths.Root, "docs");

		var roots = WorkspaceRoots.Create([upper, lower], new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseSensitive });

		Assert.AreSequenceEqual([LocalPath.Normalize(upper), LocalPath.Normalize(lower)], roots.Paths);
	}

	[TestMethod]
	public void Create_WithRootsThatDifferOnlyByCase_ThrowsUnderACaseInsensitiveComparison()
	{
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() =>
			WorkspaceRoots.Create(
				[Path.Combine(TestPaths.Root, "Docs"), Path.Combine(TestPaths.Root, "docs")],
				new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseInsensitive }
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
			DefaultPathComparison = LocalPathComparisonPolicy.CaseInsensitive,
			VolumePathComparisons = new Dictionary<string, LocalPathComparisonPolicy> { [volume] = LocalPathComparisonPolicy.CaseSensitive },
		};
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	public void Create_WithAWindowsDrivePath_ThrowsBecauseThePathIsRelative() =>
		Assert.ThrowsExactly<ArgumentException>(() => WorkspaceRoots.Create([@"C:\Projects\Workspace"], TestPaths.IdentityPolicy));

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void Create_WithARootedPathWithoutADrive_ThrowsBecauseThePathIsNotFullyQualified() =>
		Assert.ThrowsExactly<ArgumentException>(() => WorkspaceRoots.Create(["/home/user/workspace"], TestPaths.IdentityPolicy));
}
