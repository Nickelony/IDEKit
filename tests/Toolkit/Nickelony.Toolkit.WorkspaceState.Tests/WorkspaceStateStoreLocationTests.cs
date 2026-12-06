using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.WorkspaceState.Tests;

/// <summary>
/// Covers the places a workspace's state can live in: a folder below the root, the application data of the user,
/// and any other folder.
/// </summary>
[TestClass]
public sealed class WorkspaceStateStoreLocationTests
{
	private static readonly string s_root = LocalPath.Normalize(Path.Combine(Path.GetTempPath(), "ws-location", "Maps"));
	private static readonly string s_userData = LocalPath.Normalize(Path.Combine(Path.GetTempPath(), "ws-location", "UserData"));

	[TestMethod]
	public void CreateInWorkspace_PlacesTheStateFolderBelowTheRoot()
	{
		var store = WorkspaceStateStore.CreateInWorkspace(
			s_root + Path.DirectorySeparatorChar,
			".mapeditor",
			LocalPathComparisonPolicy.CaseSensitive
		);

		Assert.AreEqual(s_root, store.RootFolderPath);
		Assert.AreEqual(Path.Combine(s_root, ".mapeditor"), store.StateFolderPath);
		Assert.AreEqual(LocalPathComparisonPolicy.CaseSensitive, store.PathComparison);
	}

	[TestMethod]
	public void CreateInWorkspace_CreatesNothingOnDisk()
	{
		using var temp = new TemporaryFolder();

		var store = WorkspaceStateStore.CreateInWorkspace(temp.Path, ".state", LocalPathComparisonPolicy.ForCurrentPlatform);

		Assert.IsFalse(Directory.Exists(store.StateFolderPath));
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("   ")]
	[DataRow(".")]
	[DataRow("..")]
	[DataRow("a/b")]
	[DataRow("a\\b")]
	[DataRow("a:b")]
	[DataRow("state.")]
	[DataRow("state ")]
	[DataRow("a|b")]
	public void CreateInWorkspace_WithAFolderNameThatIsNoSingleName_Throws(string folderName)
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			WorkspaceStateStore.CreateInWorkspace(s_root, folderName, LocalPathComparisonPolicy.ForCurrentPlatform)
		);
	}

	[TestMethod]
	public void CreateInWorkspace_WithNullArguments_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() =>
			WorkspaceStateStore.CreateInWorkspace(null!, ".state", LocalPathComparisonPolicy.ForCurrentPlatform)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			WorkspaceStateStore.CreateInWorkspace(s_root, null!, LocalPathComparisonPolicy.ForCurrentPlatform)
		);
	}

	[TestMethod]
	public void CreateInUserData_NamesTheFolderByAHashOfTheRoot()
	{
		var store = WorkspaceStateStore.CreateInUserData(s_root, s_userData, LocalPathComparisonPolicy.CaseSensitive);

		Assert.AreEqual(s_root, store.RootFolderPath);
		Assert.AreEqual(s_userData, Path.GetDirectoryName(store.StateFolderPath));

		string name = Path.GetFileName(store.StateFolderPath);

		Assert.AreEqual(32, name.Length);
		Assert.IsTrue(name.All(character => character is (>= '0' and <= '9') or (>= 'a' and <= 'f')), name);
		Assert.AreEqual(WorkspaceStateHash.Compute(s_root, LocalPathComparisonPolicy.CaseSensitive), name);
	}

	[TestMethod]
	public void CreateInUserData_WhereCaseIsIgnored_GivesOneFolderForEverySpellingOfTheRoot()
	{
		LocalPathComparisonPolicy policy = LocalPathComparisonPolicy.CaseInsensitive;

		string expected = WorkspaceStateStore.CreateInUserData(s_root, s_userData, policy).StateFolderPath;

		Assert.AreEqual(expected, WorkspaceStateStore.CreateInUserData(s_root.ToUpperInvariant(), s_userData, policy).StateFolderPath);
		Assert.AreEqual(expected, WorkspaceStateStore.CreateInUserData(s_root.ToLowerInvariant(), s_userData, policy).StateFolderPath);
		Assert.AreEqual(expected, WorkspaceStateStore.CreateInUserData(s_root + Path.DirectorySeparatorChar, s_userData, policy).StateFolderPath);
	}

	[TestMethod]
	public void CreateInUserData_WhereCaseMatters_SeparatesTheSpellingsOfTheRoot()
	{
		LocalPathComparisonPolicy policy = LocalPathComparisonPolicy.CaseSensitive;

		string original = WorkspaceStateStore.CreateInUserData(s_root, s_userData, policy).StateFolderPath;

		Assert.AreNotEqual(original, WorkspaceStateStore.CreateInUserData(s_root.ToUpperInvariant(), s_userData, policy).StateFolderPath);
		Assert.AreEqual(original, WorkspaceStateStore.CreateInUserData(s_root + Path.DirectorySeparatorChar, s_userData, policy).StateFolderPath);
	}

	[TestMethod]
	public void CreateInUserData_GivesTwoRootsTwoFolders()
	{
		LocalPathComparisonPolicy policy = LocalPathComparisonPolicy.ForCurrentPlatform;

		string first = WorkspaceStateStore.CreateInUserData(s_root, s_userData, policy).StateFolderPath;
		string second = WorkspaceStateStore.CreateInUserData(s_root + "2", s_userData, policy).StateFolderPath;

		Assert.AreNotEqual(first, second);
	}

	[TestMethod]
	public void CreateInUserData_WithARelativeOrNullPath_Throws()
	{
		LocalPathComparisonPolicy policy = LocalPathComparisonPolicy.ForCurrentPlatform;

		Assert.ThrowsExactly<ArgumentException>(() => WorkspaceStateStore.CreateInUserData("maps", s_userData, policy));
		Assert.ThrowsExactly<ArgumentException>(() => WorkspaceStateStore.CreateInUserData(s_root, "data", policy));
		Assert.ThrowsExactly<ArgumentNullException>(() => WorkspaceStateStore.CreateInUserData(null!, s_userData, policy));
		Assert.ThrowsExactly<ArgumentNullException>(() => WorkspaceStateStore.CreateInUserData(s_root, null!, policy));
	}

	[TestMethod]
	public void Constructor_NormalizesBothPaths()
	{
		string state = Path.Combine(s_userData, "elsewhere");

		var store = new WorkspaceStateStore(
			s_root + Path.DirectorySeparatorChar,
			state + Path.DirectorySeparatorChar,
			LocalPathComparisonPolicy.CaseSensitive
		);

		Assert.AreEqual(s_root, store.RootFolderPath);
		Assert.AreEqual(state, store.StateFolderPath);
	}

	[TestMethod]
	public void Constructor_WithARelativeOrNullPath_Throws()
	{
		LocalPathComparisonPolicy policy = LocalPathComparisonPolicy.ForCurrentPlatform;

		Assert.ThrowsExactly<ArgumentException>(() => new WorkspaceStateStore("maps", s_userData, policy));
		Assert.ThrowsExactly<ArgumentException>(() => new WorkspaceStateStore(s_root, "state", policy));
		Assert.ThrowsExactly<ArgumentNullException>(() => new WorkspaceStateStore(null!, s_userData, policy));
		Assert.ThrowsExactly<ArgumentNullException>(() => new WorkspaceStateStore(s_root, null!, policy));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void TheConstructorAndBothFactories_WithAPathThatNamesAStream_ThrowNotSupported()
	{
		LocalPathComparisonPolicy policy = LocalPathComparisonPolicy.ForCurrentPlatform;
		string stream = s_root + ":stream";

		Assert.ThrowsExactly<NotSupportedException>(() => new WorkspaceStateStore(stream, s_userData, policy));
		Assert.ThrowsExactly<NotSupportedException>(() => WorkspaceStateStore.CreateInWorkspace(stream, ".state", policy));
		Assert.ThrowsExactly<NotSupportedException>(() => WorkspaceStateStore.CreateInUserData(stream, s_userData, policy));
		Assert.ThrowsExactly<NotSupportedException>(() => WorkspaceStateStore.CreateInUserData(s_root, stream, policy));
	}
}
