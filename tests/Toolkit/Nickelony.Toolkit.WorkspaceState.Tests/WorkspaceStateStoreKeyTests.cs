using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.WorkspaceState.Tests;

/// <summary>
/// Covers the keys of documents: a path below the root is relative with slashes, any other path is its full
/// normalized path.
/// </summary>
[TestClass]
public sealed class WorkspaceStateStoreKeyTests
{
	private static readonly string s_root = LocalPath.Normalize(Path.Combine(Path.GetTempPath(), "ws-keys", "Maps"));

	private static readonly string s_outside = LocalPath.Normalize(
		Path.Combine(path1: Path.GetTempPath(), path2: "ws-keys", path3: "Elsewhere", path4: "door.map")
	);

	private static WorkspaceStateStore Create(LocalPathComparisonPolicy policy) => WorkspaceStateStore.CreateInWorkspace(s_root, ".state", policy);

	[TestMethod]
	public void TryGetKey_OfADocumentBelowTheRoot_IsThePathFromTheRootWithSlashes()
	{
		WorkspaceStateStore store = Create(LocalPathComparisonPolicy.CaseSensitive);

		Assert.IsTrue(store.TryGetKey(Path.Combine(s_root, "Hall", "door.map"), out string key));
		Assert.AreEqual("Hall/door.map", key);

		Assert.IsTrue(store.TryGetKey(Path.Combine(s_root, "level.map"), out key));
		Assert.AreEqual("level.map", key);
	}

	[TestMethod]
	public void TryGetKey_OfADocumentOutsideTheRoot_IsItsNormalizedFullPath()
	{
		WorkspaceStateStore store = Create(LocalPathComparisonPolicy.CaseSensitive);

		Assert.IsTrue(store.TryGetKey(s_outside, out string key));
		Assert.AreEqual(s_outside, key);
	}

	[TestMethod]
	public void TryGetKey_OfASiblingThatSharesTheNamePrefixOfTheRoot_IsOutsideTheRoot()
	{
		WorkspaceStateStore store = Create(LocalPathComparisonPolicy.CaseSensitive);
		string sibling = Path.Combine(s_root + "2", "door.map");

		Assert.IsTrue(store.TryGetKey(sibling, out string key));
		Assert.AreEqual(LocalPath.Normalize(sibling), key);
	}

	[TestMethod]
	public void TryGetKey_NormalizesThePathFirst()
	{
		WorkspaceStateStore store = Create(LocalPathComparisonPolicy.CaseSensitive);

		Assert.IsTrue(store.TryGetKey(Path.Combine(s_root, "Hall", "..", "Rooms", "door.map"), out string key));
		Assert.AreEqual("Rooms/door.map", key);
	}

	[TestMethod]
	public void TryGetKey_WhereCaseIsIgnored_TakesADifferentlySpelledRootAsTheRoot()
	{
		WorkspaceStateStore store = Create(LocalPathComparisonPolicy.CaseInsensitive);

		Assert.IsTrue(store.TryGetKey(Path.Combine(s_root.ToUpperInvariant(), "Hall", "door.map"), out string key));
		Assert.AreEqual("Hall/door.map", key);
	}

	[TestMethod]
	public void TryGetKey_WhereCaseMatters_TakesADifferentlySpelledRootAsAnotherFolder()
	{
		WorkspaceStateStore store = Create(LocalPathComparisonPolicy.CaseSensitive);
		string path = Path.Combine(s_root.ToUpperInvariant(), "Hall", "door.map");

		Assert.IsTrue(store.TryGetKey(path, out string key));
		Assert.AreEqual(LocalPath.Normalize(path), key);
	}

	[TestMethod]
	[DataRow(null)]
	[DataRow("")]
	[DataRow("   ")]
	[DataRow("Hall/door.map")]
	public void TryGetKey_OfNoFullyQualifiedPath_IsFalse(string? filePath)
	{
		WorkspaceStateStore store = Create(LocalPathComparisonPolicy.CaseSensitive);

		Assert.IsFalse(store.TryGetKey(filePath, out string key));
		Assert.AreEqual(string.Empty, key);
	}

	[TestMethod]
	public void TryGetKey_OfTheRootItself_IsFalse()
	{
		WorkspaceStateStore store = Create(LocalPathComparisonPolicy.CaseSensitive);

		Assert.IsFalse(store.TryGetKey(s_root, out string key));
		Assert.AreEqual(string.Empty, key);
	}

	[TestMethod]
	public void TryGetFilePath_OfARelativeKey_IsThePathBelowTheRoot()
	{
		WorkspaceStateStore store = Create(LocalPathComparisonPolicy.CaseSensitive);

		Assert.IsTrue(store.TryGetFilePath("Hall/door.map", out string filePath));
		Assert.AreEqual(Path.Combine(s_root, "Hall", "door.map"), filePath);
	}

	[TestMethod]
	public void TryGetFilePath_OfAFullPathKey_IsThatPath()
	{
		WorkspaceStateStore store = Create(LocalPathComparisonPolicy.CaseSensitive);

		Assert.IsTrue(store.TryGetFilePath(s_outside, out string filePath));
		Assert.AreEqual(s_outside, filePath);
	}

	[TestMethod]
	public void TryGetFilePath_MapsEveryKeyBackToItsDocument()
	{
		WorkspaceStateStore store = Create(LocalPathComparisonPolicy.CaseSensitive);

		foreach (
			string path in new[]
			{
				Path.Combine(s_root, "level.map"),
				Path.Combine(path1: s_root, path2: "Hall", path3: "Deep", path4: "door.map"),
				s_outside,
			}
		)
		{
			Assert.IsTrue(store.TryGetKey(path, out string key));
			Assert.IsTrue(store.TryGetFilePath(key, out string back));
			Assert.AreEqual(path, back);
		}
	}

	[TestMethod]
	[DataRow(null)]
	[DataRow("")]
	[DataRow("   ")]
	[DataRow("../door.map")]
	[DataRow("Hall/../../door.map")]
	[DataRow("Hall/..")]
	public void TryGetFilePath_OfNoKeyBelowTheRoot_IsFalse(string? key)
	{
		WorkspaceStateStore store = Create(LocalPathComparisonPolicy.CaseSensitive);

		Assert.IsFalse(store.TryGetFilePath(key, out string filePath));
		Assert.AreEqual(string.Empty, filePath);
	}
}
