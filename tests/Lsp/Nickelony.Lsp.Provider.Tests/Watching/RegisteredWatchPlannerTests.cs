using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers which folders and file patterns the watchers a server registered add to the watching of the profile.
/// </summary>
[TestClass]
public sealed class RegisteredWatchPlannerTests
{
	private const WatchKinds AllKinds = WatchKinds.Create | WatchKinds.Change | WatchKinds.Delete;

	private static readonly string[] s_roots = [TestPaths.Root];

	private static readonly FileWatchSpecification[] s_profile = [new("*.lua", IncludeSubdirectories: true)];

	private static FileSystemWatcherPayload Watcher(string pattern, string? baseUri = null, WatchKinds kind = AllKinds) =>
		new(pattern, baseUri, kind);

	private static IReadOnlyList<RegisteredWatchPlan> Plan(params FileSystemWatcherPayload[] watchers) =>
		RegisteredWatchPlanner.Plan(
			watchers,
			workspaceRootFolderPaths: s_roots,
			profileSpecifications: s_profile,
			identityPolicy: TestPaths.IdentityPolicy
		);

	private static string Described(RegisteredWatchPlan plan) =>
		Path.GetRelativePath(TestPaths.Root, plan.FolderPath) + ":" + string.Join(",", plan.Specifications.Select(Described));

	private static string Described(FileWatchSpecification specification) =>
		(specification.IncludeSubdirectories ? "**/" : "") + specification.Filter;

	[TestMethod]
	public void Plan_ARecursivePatternForFilesTheProfileDoesNotWatch_WatchesTheRootForThem()
	{
		IReadOnlyList<RegisteredWatchPlan> plans = Plan(Watcher("**/*.cfg"));
		Assert.AreSequenceEqual([".:**/*.cfg"], [.. plans.Select(Described)]);
	}

	[TestMethod]
	public void Plan_APatternTheProfileAlreadyWatches_PlansNothing() =>
		Assert.IsEmpty(Plan(Watcher("**/*.lua"), Watcher("Scripts/*.lua"), Watcher("*.lua")));

	[TestMethod]
	public void Plan_APatternWithoutASlash_NamesTheFileAtAnyDepth()
	{
		IReadOnlyList<RegisteredWatchPlan> plans = Plan(Watcher(".luarc.json"));
		Assert.AreSequenceEqual([".:**/.luarc.json"], [.. plans.Select(Described)]);
	}

	[TestMethod]
	public void Plan_LiteralFoldersBeforeTheFirstGlobSegment_BecomeTheFolder()
	{
		IReadOnlyList<RegisteredWatchPlan> plans = Plan(Watcher("config/*.json"), Watcher("src/generated/**/*.cfg"));
		Assert.AreSequenceEqual(["config:*.json", Path.Combine("src", "generated") + ":**/*.cfg"], [.. plans.Select(Described)]);
	}

	[TestMethod]
	public void Plan_AlternativesInTheFileName_PlanOneSpecificationEach()
	{
		IReadOnlyList<RegisteredWatchPlan> plans = Plan(Watcher("**/*.{cfg,ini}"));
		Assert.AreSequenceEqual([".:**/*.cfg,**/*.ini"], [.. plans.Select(Described)]);
	}

	[TestMethod]
	public void Plan_ACharacterRangeInTheFileName_WatchesEveryFileBecauseTheSenderNarrowsIt()
	{
		IReadOnlyList<RegisteredWatchPlan> plans = Plan(Watcher("**/[ab].cfg"));
		Assert.AreSequenceEqual([".:**/*"], [.. plans.Select(Described)]);
	}

	[TestMethod]
	public void Plan_ARelativePatternWithABaseOutsideTheRoots_WatchesThatBase()
	{
		string other = Path.Combine(TestPaths.SecondaryRoot, "settings");
		IReadOnlyList<RegisteredWatchPlan> plans = Plan(Watcher("*.json", FileUriConversion.FromPath(other)));

		Assert.HasCount(1, plans);
		Assert.AreEqual(other, plans[0].FolderPath);
		Assert.AreSequenceEqual(["**/*.json"], [.. plans[0].Specifications.Select(Described)]);
	}

	[TestMethod]
	public void Plan_ARelativePatternWhoseBaseIsNotALocalFolder_PlansNothing() =>
		Assert.IsEmpty(Plan(Watcher("*.json", "https://example.com/settings"), Watcher("*.json", "not a uri")));

	[TestMethod]
	public void Plan_AnAbsolutePattern_WatchesItsLiteralFolder()
	{
		string other = Path.Combine(TestPaths.SecondaryRoot, "settings");
		string pattern = other.Replace('\\', '/') + "/**/*.cfg";

		IReadOnlyList<RegisteredWatchPlan> plans = Plan(Watcher(pattern));

		Assert.HasCount(1, plans);
		Assert.AreEqual(other, plans[0].FolderPath);
		Assert.AreSequenceEqual(["**/*.cfg"], [.. plans[0].Specifications.Select(Described)]);
	}

	[TestMethod]
	public void Plan_AWatcherOfNoKind_PlansNothing() => Assert.IsEmpty(Plan(Watcher("**/*.cfg", baseUri: null, WatchKinds.None)));

	[TestMethod]
	public void Plan_SeveralWatchersOfOneFolder_MergeAndLetARecursivePatternAbsorbItsDirectTwin()
	{
		IReadOnlyList<RegisteredWatchPlan> plans = Plan(
			Watcher("config/*.cfg"),
			Watcher("config/**/*.cfg"),
			Watcher("config/*.ini"),
			Watcher("config/*.ini")
		);

		Assert.AreSequenceEqual(["config:**/*.cfg,*.ini"], [.. plans.Select(Described)]);
	}

	[TestMethod]
	public void Plan_ARootPatternTheProfileWatchesOnlyDirectly_StillWatchesTheDeeperFiles()
	{
		FileWatchSpecification[] direct = [new("*.cfg", IncludeSubdirectories: false)];

		IReadOnlyList<RegisteredWatchPlan> plans = RegisteredWatchPlanner.Plan(
			watchers: [Watcher("**/*.cfg")],
			workspaceRootFolderPaths: s_roots,
			profileSpecifications: direct,
			identityPolicy: TestPaths.IdentityPolicy
		);

		Assert.AreSequenceEqual([".:**/*.cfg"], [.. plans.Select(Described)]);

		Assert.IsEmpty(
			RegisteredWatchPlanner.Plan(
				watchers: [Watcher("*.cfg", baseUri: null)],
				workspaceRootFolderPaths: s_roots,
				profileSpecifications: [new("*.cfg", IncludeSubdirectories: true)],
				identityPolicy: TestPaths.IdentityPolicy
			)
		);
	}

	[TestMethod]
	public void Watches_DistinguishesADirectChildFromADeeperFile()
	{
		FileWatchSpecification[] direct = [new("*.cfg", IncludeSubdirectories: false)];
		FileWatchSpecification[] recursive = [new("*.cfg", IncludeSubdirectories: true)];

		string child = Path.Combine(TestPaths.Root, "a.cfg");
		string deeper = Path.Combine(TestPaths.Root, "sub", "a.cfg");
		string other = Path.Combine(TestPaths.Root, "a.txt");
		string outside = Path.Combine(TestPaths.SecondaryRoot, "a.cfg");

		Assert.IsTrue(
			RegisteredWatchPlanner.Watches(
				specifications: direct,
				folderPath: TestPaths.Root,
				normalizedPath: child,
				pathComparison: TestPaths.PathComparison
			)
		);

		Assert.IsFalse(
			RegisteredWatchPlanner.Watches(
				specifications: direct,
				folderPath: TestPaths.Root,
				normalizedPath: deeper,
				pathComparison: TestPaths.PathComparison
			)
		);

		Assert.IsTrue(
			RegisteredWatchPlanner.Watches(
				specifications: recursive,
				folderPath: TestPaths.Root,
				normalizedPath: deeper,
				pathComparison: TestPaths.PathComparison
			)
		);

		Assert.IsFalse(
			RegisteredWatchPlanner.Watches(
				specifications: recursive,
				folderPath: TestPaths.Root,
				normalizedPath: other,
				pathComparison: TestPaths.PathComparison
			)
		);

		Assert.IsFalse(
			RegisteredWatchPlanner.Watches(
				specifications: recursive,
				folderPath: TestPaths.Root,
				normalizedPath: outside,
				pathComparison: TestPaths.PathComparison
			)
		);
	}
}
