using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.Tasks.Tests;

/// <summary>Covers how a matcher turns the file name that a tool printed into a full path.</summary>
[TestClass]
public sealed partial class ProblemMatcherFileLocationTests
{
	private static ProblemMatcher MatcherOf(ProblemFileLocationMode mode, string? rootPath = null)
	{
		return new()
		{
			FileLocation = mode,
			FileRootPath = rootPath,
			Patterns = [new ProblemPattern { Regex = FileAndMessage() }],
		};
	}

	private static string? FileOf(ProblemMatcher matcher, string printed, string? defaultRootPath = null) =>
		matcher.CreateSession(defaultRootPath).HandleLine($"{printed}: text")?.FilePath;

	[TestMethod]
	public void Absolute_AFullyQualifiedName_IsNormalized()
	{
		using var directory = new TemporaryDirectory("tasks-");
		string printed = Path.Combine(path1: directory.Path, path2: "sub", path3: "..", path4: "a.cs");

		Assert.AreEqual(LocalPath.Normalize(Path.Combine(directory.Path, "a.cs")), FileOf(MatcherOf(ProblemFileLocationMode.Absolute), printed));
	}

	[TestMethod]
	public void Absolute_ARelativeName_NamesNoFile()
	{
		using var directory = new TemporaryDirectory("tasks-");
		Assert.IsNull(FileOf(MatcherOf(ProblemFileLocationMode.Absolute), Path.Combine("src", "a.cs"), directory.Path));
	}

	[TestMethod]
	public void Relative_ARelativeName_IsJoinedToTheFolder()
	{
		using var directory = new TemporaryDirectory("tasks-");

		string? file = FileOf(MatcherOf(ProblemFileLocationMode.Relative), Path.Combine("src", "a.cs"), directory.Path);

		Assert.AreEqual(LocalPath.Normalize(Path.Combine(directory.Path, "src", "a.cs")), file);
	}

	[TestMethod]
	public void Relative_ANameThatOpensWithASeparator_IsStillRelativeToTheFolder()
	{
		using var directory = new TemporaryDirectory("tasks-");

		string? file = FileOf(MatcherOf(ProblemFileLocationMode.Relative), "/src/a.cs", directory.Path);

		Assert.AreEqual(LocalPath.Normalize(Path.Combine(directory.Path, "src", "a.cs")), file);
	}

	[TestMethod]
	public void Relative_AFullyQualifiedName_StaysAsItIs()
	{
		using var directory = new TemporaryDirectory("tasks-");
		string printed = Path.Combine(directory.Path, "a.cs");

		Assert.AreEqual(LocalPath.Normalize(printed), FileOf(MatcherOf(ProblemFileLocationMode.Relative), printed, Path.GetTempPath()));
	}

	[TestMethod]
	public void Relative_WithNoFolder_NamesNoFile() => Assert.IsNull(FileOf(MatcherOf(ProblemFileLocationMode.Relative), "a.cs"));

	[TestMethod]
	public void Either_AFullyQualifiedName_IsUsedAsItIsWhenTheFileExists()
	{
		using var directory = new TemporaryDirectory("tasks-");
		string path = directory.GetFilePath("a.cs");
		File.WriteAllText(path, string.Empty);

		Assert.AreEqual(LocalPath.Normalize(path), FileOf(MatcherOf(ProblemFileLocationMode.Either), path, Path.GetTempPath()));
	}

	[TestMethod]
	public void Either_ARelativeName_IsJoinedToTheFolder()
	{
		using var directory = new TemporaryDirectory("tasks-");

		string? file = FileOf(MatcherOf(ProblemFileLocationMode.Either), Path.Combine("src", "a.cs"), directory.Path);

		Assert.AreEqual(LocalPath.Normalize(Path.Combine(directory.Path, "src", "a.cs")), file);
	}

	[TestMethod]
	public void Either_ARootedNameThatOnlyExistsBelowTheFolder_ReadsItRelativeToTheFolder()
	{
		using var directory = new TemporaryDirectory("tasks-");
		string below = Path.Combine(directory.Path, "src", "a.cs");
		Directory.CreateDirectory(Path.GetDirectoryName(below)!);
		File.WriteAllText(below, string.Empty);

		// The tool printed a name that opens with a separator, as a path relative to the project root, and no such file exists at the root of the drive.
		string? file = FileOf(MatcherOf(ProblemFileLocationMode.Either), "/src/a.cs", directory.Path);

		Assert.AreEqual(LocalPath.Normalize(below), file);
	}

	[TestMethod]
	public void Either_AFullyQualifiedNameThatDoesNotExist_StaysAsItIs()
	{
		using var directory = new TemporaryDirectory("tasks-");
		string printed = Path.Combine(directory.Path, "missing.cs");

		Assert.AreEqual(LocalPath.Normalize(printed), FileOf(MatcherOf(ProblemFileLocationMode.Either), printed, directory.Path));
	}

	[TestMethod]
	public void Either_ARelativeNameWithNoFolder_NamesNoFile() => Assert.IsNull(FileOf(MatcherOf(ProblemFileLocationMode.Either), "a.cs"));

	[TestMethod]
	public void FileLocation_TheDefault_IsEither()
	{
		Assert.AreEqual(
			ProblemFileLocationMode.Either,
			new ProblemMatcher { Patterns = [new ProblemPattern { Regex = MessageOnly() }] }.FileLocation
		);
	}

	[TestMethod]
	public void FileRootPath_OfTheMatcher_WinsOverTheFolderOfTheSession()
	{
		using var matcherRoot = new TemporaryDirectory("tasks-matcher-");
		using var sessionRoot = new TemporaryDirectory("tasks-session-");

		string? file = FileOf(MatcherOf(ProblemFileLocationMode.Relative, matcherRoot.Path), "a.cs", sessionRoot.Path);

		Assert.AreEqual(LocalPath.Normalize(Path.Combine(matcherRoot.Path, "a.cs")), file);
	}

	[TestMethod]
	public void FileRootPath_Unset_TakesTheFolderOfTheSession()
	{
		using var sessionRoot = new TemporaryDirectory("tasks-session-");

		string? file = FileOf(MatcherOf(ProblemFileLocationMode.Relative), "a.cs", sessionRoot.Path);

		Assert.AreEqual(LocalPath.Normalize(Path.Combine(sessionRoot.Path, "a.cs")), file);
	}

	[GeneratedRegex(@"^(?<file>.+?): (?<message>.+)$", RegexOptions.CultureInvariant)]
	private static partial Regex FileAndMessage();

	[GeneratedRegex("(?<message>.+)")]
	private static partial Regex MessageOnly();
}
