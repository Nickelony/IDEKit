using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>Covers which file changes the watchers registered by the server ask for.</summary>
[TestClass]
public sealed class RegisteredFileWatcherFilterTests
{
	private const WatchKinds AllKinds = WatchKinds.Create | WatchKinds.Change | WatchKinds.Delete;

	private static readonly string[] s_roots = [TestPaths.Root];

	private static FileSystemWatcherPayload Watcher(string pattern, WatchKinds kind = AllKinds, string? baseUri = null) =>
		new(pattern, baseUri, kind);

	private static bool Accepts(FileSystemWatcherPayload watcher, string path, FileChangeKind kind = FileChangeKind.Changed) =>
		new RegisteredFileWatcherFilter([watcher], TestPaths.IdentityPolicy).Accepts(new FileChange(path, kind), s_roots);

	[TestMethod]
	public void Accepts_ARecursiveExtensionPattern_MatchesTheFilesOfEveryDepth()
	{
		FileSystemWatcherPayload watcher = Watcher("**/*.lua");

		Assert.IsTrue(Accepts(watcher, TestPaths.Script("a.lua")));
		Assert.IsTrue(Accepts(watcher, Path.Combine(path1: TestPaths.Root, path2: "deep", path3: "er", path4: "b.lua")));
		Assert.IsFalse(Accepts(watcher, TestPaths.Script("a.txt")));
	}

	[TestMethod]
	public void Accepts_APatternAnchoredAtTheRoot_MatchesOnlyBelowThatFolder()
	{
		FileSystemWatcherPayload watcher = Watcher("Scripts/**/*.lua");

		Assert.IsTrue(Accepts(watcher, TestPaths.Script("a.lua")));
		Assert.IsFalse(Accepts(watcher, Path.Combine(TestPaths.Root, "Other", "a.lua")));
	}

	[TestMethod]
	public void Accepts_AlternativesInBraces_MatchEachAlternative()
	{
		FileSystemWatcherPayload watcher = Watcher("**/*.{lua,json}");

		Assert.IsTrue(Accepts(watcher, TestPaths.Script("a.lua")));
		Assert.IsTrue(Accepts(watcher, TestPaths.Script("a.json")));
		Assert.IsFalse(Accepts(watcher, TestPaths.Script("a.cs")));
	}

	[TestMethod]
	public void Accepts_APatternWithoutASlash_MatchesTheFileNameAtAnyDepth()
	{
		FileSystemWatcherPayload watcher = Watcher(".luarc.json");

		Assert.IsTrue(Accepts(watcher, Path.Combine(TestPaths.Root, ".luarc.json")));
		Assert.IsTrue(Accepts(watcher, Path.Combine(TestPaths.Root, "sub", ".luarc.json")));
		Assert.IsFalse(Accepts(watcher, TestPaths.Script("other.json")));
	}

	[TestMethod]
	public void Accepts_AWatcherThatWantsOnlyDeletes_RejectsTheOtherKinds()
	{
		FileSystemWatcherPayload watcher = Watcher("**/*.lua", WatchKinds.Delete);
		string path = TestPaths.Script("a.lua");

		Assert.IsTrue(Accepts(watcher, path, FileChangeKind.Deleted));
		Assert.IsFalse(Accepts(watcher, path, FileChangeKind.Created));
		Assert.IsFalse(Accepts(watcher, path, FileChangeKind.Changed));
	}

	[TestMethod]
	public void Accepts_ARelativePattern_MatchesBelowItsBaseOnly()
	{
		string baseUri = FileUriConversion.FromPath(Path.Combine(TestPaths.Root, "Scripts"));
		FileSystemWatcherPayload watcher = Watcher("*.lua", baseUri: baseUri);

		Assert.IsTrue(Accepts(watcher, TestPaths.Script("a.lua")));
		Assert.IsFalse(Accepts(watcher, Path.Combine(TestPaths.Root, "Other", "a.lua")));
	}

	[TestMethod]
	public void Accepts_ARelativePatternWithAnUnusableBase_MatchesNothing()
	{
		FileSystemWatcherPayload watcher = Watcher("**/*.lua", baseUri: "untitled:Scratch");
		Assert.IsFalse(Accepts(watcher, TestPaths.Script("a.lua")));
	}

	[TestMethod]
	public void Accepts_APatternWithACharacterRange_AcceptsEveryPathOfItsKinds()
	{
		FileSystemWatcherPayload watcher = Watcher("**/file.[0-9]", WatchKinds.Change);

		Assert.IsTrue(Accepts(watcher, TestPaths.Script("unrelated.txt")));
		Assert.IsFalse(Accepts(watcher, TestPaths.Script("unrelated.txt"), FileChangeKind.Deleted));
	}

	[TestMethod]
	public void Accepts_WithSeveralWatchers_AcceptsWhenAnyOneMatches()
	{
		var filter = new RegisteredFileWatcherFilter([Watcher("**/*.lua", WatchKinds.Create), Watcher("**/*.json")], TestPaths.IdentityPolicy);

		Assert.IsTrue(filter.Accepts(new FileChange(TestPaths.Script("a.lua"), FileChangeKind.Created), s_roots));
		Assert.IsFalse(filter.Accepts(new FileChange(TestPaths.Script("a.lua"), FileChangeKind.Changed), s_roots));
		Assert.IsTrue(filter.Accepts(new FileChange(TestPaths.Script("a.json"), FileChangeKind.Changed), s_roots));
	}
}
