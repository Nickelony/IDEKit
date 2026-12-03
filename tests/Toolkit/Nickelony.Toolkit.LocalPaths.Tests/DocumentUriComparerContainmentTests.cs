namespace Nickelony.Toolkit.LocalPaths.Tests;

[TestClass]
public sealed class DocumentUriComparerContainmentTests
{
	private static readonly string s_root = Path.GetFullPath(Path.GetPathRoot(Path.GetTempPath())!);
	private static readonly string s_work = Path.Combine(s_root, "Work");

	private static readonly LocalPathComparisonPolicy s_insensitive = LocalPathComparisonPolicy.CaseInsensitive;
	private static readonly LocalPathComparisonPolicy s_sensitive = LocalPathComparisonPolicy.CaseSensitive;

	[TestMethod]
	public void AFolderOutsideEveryVolume_FollowsTheDefaultPathComparison()
	{
		Assert.IsTrue(Comparer(s_insensitive).IsFolderOrDescendant(Join(s_work, "SRC", "A.cs"), Join(s_work, "src")));
		Assert.IsFalse(Comparer(s_sensitive).IsFolderOrDescendant(Join(s_work, "SRC", "A.cs"), Join(s_work, "src")));
	}

	[TestMethod]
	public void AFolderInsideACaseSensitiveVolume_HoldsNoCaseVariantOfItsName()
	{
		DocumentUriComparer comparer = Comparer(s_insensitive, (Join(s_work, "wsl"), s_sensitive));

		Assert.IsTrue(comparer.IsFolderOrDescendant(Join(s_work, "wsl", "Src", "a.cs"), Join(s_work, "wsl", "Src")));
		Assert.IsFalse(comparer.IsFolderOrDescendant(Join(s_work, "wsl", "SRC", "a.cs"), Join(s_work, "wsl", "Src")));

		// The default rule resolves the name of the volume root, so any spelling of it leads into the volume.
		Assert.IsTrue(comparer.IsFolderOrDescendant(Join(s_work, "WSL", "Src", "a.cs"), Join(s_work, "wsl", "Src")));
		Assert.IsFalse(comparer.IsFolderOrDescendant(Join(s_work, "WSL", "SRC", "a.cs"), Join(s_work, "wsl", "Src")));
	}

	[TestMethod]
	public void AFolderInsideACaseInsensitiveVolume_HoldsEveryCaseVariantOfItsName()
	{
		DocumentUriComparer comparer = Comparer(s_sensitive, (Join(s_work, "win"), s_insensitive));

		Assert.IsTrue(comparer.IsFolderOrDescendant(Join(s_work, "win", "SRC", "a.cs"), Join(s_work, "win", "Src")));
		Assert.IsFalse(comparer.IsFolderOrDescendant(Join(s_work, "other", "SRC", "a.cs"), Join(s_work, "other", "Src")));

		// The default rule is case-sensitive, so Work/WIN is another folder and sits outside the volume.
		Assert.IsFalse(comparer.IsFolderOrDescendant(Join(s_work, "WIN", "SRC", "a.cs"), Join(s_work, "win", "Src")));
	}

	[TestMethod]
	public void AFolderAboveANestedVolume_HoldsTheDocumentsOfTheVolumeByTheirOwnRule()
	{
		DocumentUriComparer comparer = Comparer(s_insensitive, (Join(s_work, "wsl"), s_sensitive));

		Assert.IsTrue(comparer.IsFolderOrDescendant(Join(s_work, "wsl", "Src", "a.cs"), s_work));
		Assert.IsTrue(comparer.IsFolderOrDescendant(Join(s_work, "WSL", "Src", "a.cs"), Join(s_work.ToUpperInvariant())));
		Assert.IsTrue(comparer.IsFolderOrDescendant(Join(s_work, "wsl", "Src", "a.cs"), Join(s_work, "WSL")));

		// Under the volume the rule is the rule of the volume, whatever the directory above it ignores.
		Assert.IsFalse(comparer.IsFolderOrDescendant(Join(s_work, "wsl", "Src", "a.cs"), Join(s_work, "wsl", "SRC")));
		Assert.IsTrue(comparer.IsFolderOrDescendant(Join(s_work, "other", "Src", "a.cs"), Join(s_work, "OTHER", "SRC")));
	}

	[TestMethod]
	public void ANestedVolume_TakesTheRuleOfTheInnermostVolumeThatHoldsTheFolder()
	{
		DocumentUriComparer comparer = Comparer(s_insensitive, (Join(s_work, "cs"), s_sensitive), (Join(s_work, "cs", "ci"), s_insensitive));

		Assert.IsTrue(comparer.IsFolderOrDescendant(Join(s_work, "cs", "ci", "Sub", "A.cs"), Join(s_work, "cs", "ci", "SUB")));
		Assert.IsFalse(comparer.IsFolderOrDescendant(Join(s_work, "cs", "Sub", "A.cs"), Join(s_work, "cs", "SUB")));

		// ci is read by the rule of cs, which is case-sensitive.
		Assert.IsFalse(comparer.IsFolderOrDescendant(Join(s_work, "cs", "CI", "Sub", "A.cs"), Join(s_work, "cs", "ci")));
		Assert.IsTrue(comparer.IsFolderOrDescendant(Join(s_work, "cs", "ci", "Sub", "A.cs"), Join(s_work, "CS", "ci")));
	}

	[TestMethod]
	public void ASiblingThatSharesTheNamePrefixOfTheFolder_IsNotBeneathIt()
	{
		DocumentUriComparer comparer = Comparer(s_insensitive, (Join(s_work, "wsl"), s_sensitive));

		Assert.IsFalse(comparer.IsFolderOrDescendant(Join(s_work, "wslx", "a.cs"), Join(s_work, "wsl")));
		Assert.IsFalse(comparer.IsFolderOrDescendant(Join(s_work, "Srcx", "a.cs"), Join(s_work, "src")));
		Assert.IsFalse(comparer.IsFolderOrDescendant(Join(s_work, "wsl"), Join(s_work, "wsl", "Src")));
	}

	[TestMethod]
	public void TheFolderItself_IsBeneathItself_AndADriveRootHoldsEveryPath()
	{
		DocumentUriComparer comparer = Comparer(s_insensitive, (Join(s_work, "wsl"), s_sensitive));

		Assert.IsTrue(comparer.IsFolderOrDescendant(Join(s_work, "wsl", "Src"), Join(s_work, "wsl", "Src")));
		Assert.IsTrue(comparer.IsFolderOrDescendant(Join(s_work, "WSL"), Join(s_work, "wsl")));
		Assert.IsTrue(comparer.IsFolderOrDescendant(Join(s_work, "wsl", "Src", "a.cs"), s_root));
		Assert.IsTrue(comparer.IsFolderOrDescendant(s_root, s_root));
	}

	[TestMethod]
	public void TryGetRelativePath_KeepsTheCasingOfThePathBelowTheFolder()
	{
		DocumentUriComparer comparer = Comparer(s_insensitive, (Join(s_work, "wsl"), s_sensitive));

		Assert.IsTrue(comparer.TryGetRelativePath(Join(s_work, "WSL", "Src", "A.cs"), Join(s_work, "wsl"), out string below));
		Assert.AreEqual(Join("Src", "A.cs"), below);

		Assert.IsTrue(comparer.TryGetRelativePath(Join(s_work, "WSL"), Join(s_work, "wsl"), out string itself));
		Assert.AreEqual(string.Empty, itself);

		Assert.IsTrue(comparer.TryGetRelativePath(Join(s_work, "wsl", "Src", "A.cs"), s_root, out string fromTheRoot));
		Assert.AreEqual(Join("Work", "wsl", "Src", "A.cs"), fromTheRoot);
	}

	[TestMethod]
	public void TryGetRelativePath_ForAPathOutsideTheFolder_ReportsNothing()
	{
		DocumentUriComparer comparer = Comparer(s_insensitive, (Join(s_work, "wsl"), s_sensitive));

		Assert.IsFalse(comparer.TryGetRelativePath(Join(s_work, "wsl", "SRC", "A.cs"), Join(s_work, "wsl", "Src"), out string relativePath));
		Assert.AreEqual(string.Empty, relativePath);
	}

	[TestMethod]
	public void Containment_RejectsNullArguments()
	{
		DocumentUriComparer comparer = Comparer(s_insensitive);

		Assert.ThrowsExactly<ArgumentNullException>(() => comparer.IsFolderOrDescendant(null!, s_work));
		Assert.ThrowsExactly<ArgumentNullException>(() => comparer.IsFolderOrDescendant(s_work, null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => comparer.TryGetRelativePath(null!, s_work, out _));
		Assert.ThrowsExactly<ArgumentNullException>(() => comparer.TryGetRelativePath(s_work, null!, out _));
	}

	private static string Join(params string[] segments) => System.IO.Path.Combine(segments);

	private static DocumentUriComparer Comparer(LocalPathComparisonPolicy defaultPathComparison, params (string Root, LocalPathComparisonPolicy Rule)[] volumes)
	{
		return new DocumentIdentityPolicy
		{
			DefaultPathComparison = defaultPathComparison,
			VolumePathComparisons = volumes.ToDictionary(volume => volume.Root, volume => volume.Rule),
		}.Comparer;
	}
}
