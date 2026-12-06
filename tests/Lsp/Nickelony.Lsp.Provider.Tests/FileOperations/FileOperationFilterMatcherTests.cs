using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>Covers which files of an operation the filters of a server select.</summary>
[TestClass]
public sealed class FileOperationFilterMatcherTests
{
	private static readonly string[] s_roots = [TestPaths.Root];

	private static FileOperationFilterPayload Filter(
		string glob,
		string? scheme = null,
		FileOperationPatternKind? matches = null,
		bool? ignoreCase = null
	) => new(scheme, new FileOperationPatternPayload(glob, matches, ignoreCase is { } ignore ? new FileOperationPatternOptionsPayload(ignore) : null));

	private static FileOperationDescriptor File(string path, bool isFolder = false) => new(DocumentUri.FromLocalPath(path), IsFolder: isFolder);

	private static string[] Select(FileOperationFilterPayload[] filters, params FileOperationDescriptor[] files)
	{
		return
		[
			.. FileOperationFilterMatcher
				.Select(filters, files, identityPolicy: TestPaths.IdentityPolicy, workspaceRootFolderPaths: s_roots)
				.Select(static file => file.DocumentUri.LocalPath!),
		];
	}

	[TestMethod]
	public void Select_ByGlob_KeepsTheFilesTheGlobMatchesInOrder()
	{
		string a = TestPaths.Script("a.lua");
		string b = TestPaths.Script("b.txt");
		string c = TestPaths.Script("c.lua");

		Assert.AreSequenceEqual([a, c], Select([Filter("**/*.lua")], File(a), File(b), File(c)));
	}

	[TestMethod]
	public void Select_WithoutFilters_SelectsNothing() => Assert.IsEmpty(Select([], File(TestPaths.Script("a.lua"))));

	[TestMethod]
	public void Select_ByKind_DistinguishesFilesFromFolders()
	{
		string file = TestPaths.Script("thing.lua");
		string folder = TestPaths.Script("things");

		Assert.AreSequenceEqual([file], Select([Filter("**/*", matches: FileOperationPatternKind.File)], File(file), File(folder, isFolder: true)));
		Assert.AreSequenceEqual([folder], Select([Filter("**/*", matches: FileOperationPatternKind.Folder)], File(file), File(folder, isFolder: true)));
		Assert.HasCount(2, Select([Filter("**/*")], File(file), File(folder, isFolder: true)));
	}

	[TestMethod]
	public void Select_ByScheme_RejectsAFileOfAnotherScheme()
	{
		string path = TestPaths.Script("a.lua");

		Assert.AreSequenceEqual([path], Select([Filter("**/*.lua", scheme: "file")], File(path)));
		Assert.IsEmpty(Select([Filter("**/*.lua", scheme: "untitled")], File(path)));
	}

	[TestMethod]
	public void Select_AFileThatIsNoLocalFile_IsNeverSelected()
	{
		var untitled = new FileOperationDescriptor(TestDocumentUris.Of("untitled:Scratch"));

		Assert.IsEmpty(
			FileOperationFilterMatcher.Select(filters: [Filter("**")], files: [untitled], identityPolicy: TestPaths.IdentityPolicy, workspaceRootFolderPaths: s_roots)
		);
	}

	[TestMethod]
	public void Select_AGlobThatIgnoresCase_MatchesAnyCasing()
	{
		string path = TestPaths.Script("A.LUA");
		Assert.AreSequenceEqual([path], Select([Filter("**/*.lua", ignoreCase: true)], File(path)));
	}

	[TestMethod]
	public void Select_AFilterThatDoesNotAskToIgnoreCase_FollowsTheFileCaseRuleOfTheIdentity()
	{
		FileOperationDescriptor[] files = [File(TestPaths.Script("A.LUA"))];

		var insensitive = new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseInsensitive };
		var sensitive = new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseSensitive };

		foreach (bool? ignoreCase in new bool?[] { null, false })
		{
			FileOperationFilterPayload[] filters = [Filter("**/*.lua", ignoreCase: ignoreCase)];

			Assert.HasCount(1, FileOperationFilterMatcher.Select(filters, files, insensitive, s_roots), $"ignoreCase {ignoreCase}");
			Assert.IsEmpty(FileOperationFilterMatcher.Select(filters, files, sensitive, s_roots), $"ignoreCase {ignoreCase}");
		}

		Assert.HasCount(1, FileOperationFilterMatcher.Select([Filter("**/*.lua", ignoreCase: true)], files, sensitive, s_roots));
	}

	[TestMethod]
	public void Select_AGlobAnchoredAtTheRoot_MatchesOnlyBelowThatFolder()
	{
		string inside = TestPaths.Script("a.lua");
		string outside = Path.Combine(TestPaths.Root, "Other", "a.lua");

		Assert.AreSequenceEqual([inside], Select([Filter("Scripts/**/*.lua")], File(inside), File(outside)));
	}

	[TestMethod]
	public void Select_AnyOfSeveralFilters_SelectsTheFile()
	{
		string lua = TestPaths.Script("a.lua");
		string json = TestPaths.Script("a.json");
		string other = TestPaths.Script("a.md");

		Assert.AreSequenceEqual([lua, json], Select([Filter("**/*.lua"), Filter("**/*.{json,xml}")], File(lua), File(json), File(other)));
	}
}
