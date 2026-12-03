using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.Tasks.Tests;

/// <summary>Covers how a matcher turns the file name that a tool printed into a full path.</summary>
[TestClass]
public sealed partial class ProblemMatcherFileLocationTests
{
	private static ProblemMatcher MatcherOf(ProblemFileLocationMode mode, string? baseDirectory = null)
	{
		return new()
		{
			FileLocation = mode,
			BaseDirectory = baseDirectory,
			Patterns = [new ProblemPattern { Regex = FileAndMessage() }],
		};
	}

	private static string? FileOf(ProblemMatcher matcher, string printed, string? defaultBaseDirectory = null) =>
		matcher.CreateSession(defaultBaseDirectory).HandleLine($"{printed}: text")?.FilePath;

	[TestMethod]
	public void Absolute_AFullyQualifiedName_IsNormalized()
	{
		using var directory = new TemporaryFolder("tasks-");
		string printed = Path.Combine(path1: directory.Path, path2: "sub", path3: "..", path4: "a.cs");

		Assert.AreEqual(LocalPath.Normalize(Path.Combine(directory.Path, "a.cs")), FileOf(MatcherOf(ProblemFileLocationMode.Absolute), printed));
	}

	[TestMethod]
	public void Absolute_ARelativeName_NamesNoFile()
	{
		using var directory = new TemporaryFolder("tasks-");
		Assert.IsNull(FileOf(MatcherOf(ProblemFileLocationMode.Absolute), Path.Combine("src", "a.cs"), directory.Path));
	}

	[TestMethod]
	public void Relative_ARelativeName_IsJoinedToTheFolder()
	{
		using var directory = new TemporaryFolder("tasks-");

		string? file = FileOf(MatcherOf(ProblemFileLocationMode.Relative), Path.Combine("src", "a.cs"), directory.Path);

		Assert.AreEqual(LocalPath.Normalize(Path.Combine(directory.Path, "src", "a.cs")), file);
	}

	[TestMethod]
	public void Relative_ANameThatOpensWithASeparator_IsStillRelativeToTheFolder()
	{
		using var directory = new TemporaryFolder("tasks-");

		string? file = FileOf(MatcherOf(ProblemFileLocationMode.Relative), "/src/a.cs", directory.Path);

		Assert.AreEqual(LocalPath.Normalize(Path.Combine(directory.Path, "src", "a.cs")), file);
	}

	[TestMethod]
	public void Relative_AFullyQualifiedName_StaysAsItIs()
	{
		using var directory = new TemporaryFolder("tasks-");
		string printed = Path.Combine(directory.Path, "a.cs");

		Assert.AreEqual(LocalPath.Normalize(printed), FileOf(MatcherOf(ProblemFileLocationMode.Relative), printed, Path.GetTempPath()));
	}

	[TestMethod]
	public void Relative_WithNoFolder_NamesNoFile() => Assert.IsNull(FileOf(MatcherOf(ProblemFileLocationMode.Relative), "a.cs"));

	[TestMethod]
	public void AutoDetect_AFullyQualifiedName_IsUsedAsItIsWhenTheFileExists()
	{
		using var directory = new TemporaryFolder("tasks-");
		string path = directory.GetFilePath("a.cs");
		File.WriteAllText(path, string.Empty);

		Assert.AreEqual(LocalPath.Normalize(path), FileOf(MatcherOf(ProblemFileLocationMode.AutoDetect), path, Path.GetTempPath()));
	}

	[TestMethod]
	public void AutoDetect_ARelativeName_IsJoinedToTheFolder()
	{
		using var directory = new TemporaryFolder("tasks-");

		string? file = FileOf(MatcherOf(ProblemFileLocationMode.AutoDetect), Path.Combine("src", "a.cs"), directory.Path);

		Assert.AreEqual(LocalPath.Normalize(Path.Combine(directory.Path, "src", "a.cs")), file);
	}

	[TestMethod]
	public void AutoDetect_ARootedNameThatOnlyExistsBelowTheFolder_ReadsItRelativeToTheFolder()
	{
		using var directory = new TemporaryFolder("tasks-");
		string below = Path.Combine(directory.Path, "src", "a.cs");
		Directory.CreateDirectory(Path.GetDirectoryName(below)!);
		File.WriteAllText(below, string.Empty);

		// The tool printed a name that opens with a separator, as a path relative to the project root, and no such file exists at the root of the drive.
		string? file = FileOf(MatcherOf(ProblemFileLocationMode.AutoDetect), "/src/a.cs", directory.Path);

		Assert.AreEqual(LocalPath.Normalize(below), file);
	}

	[TestMethod]
	public void AutoDetect_AFullyQualifiedNameThatDoesNotExist_StaysAsItIs()
	{
		using var directory = new TemporaryFolder("tasks-");
		string printed = Path.Combine(directory.Path, "missing.cs");

		Assert.AreEqual(LocalPath.Normalize(printed), FileOf(MatcherOf(ProblemFileLocationMode.AutoDetect), printed, directory.Path));
	}

	[TestMethod]
	public void AutoDetect_ARelativeNameWithNoFolder_NamesNoFile() => Assert.IsNull(FileOf(MatcherOf(ProblemFileLocationMode.AutoDetect), "a.cs"));

	[TestMethod]
	public void FileLocation_TheDefault_IsAutoDetect()
	{
		Assert.AreEqual(
			ProblemFileLocationMode.AutoDetect,
			new ProblemMatcher { Patterns = [new ProblemPattern { Regex = MessageOnly() }] }.FileLocation
		);
	}

	[TestMethod]
	public void BaseDirectory_OfTheMatcher_WinsOverTheFolderOfTheSession()
	{
		using var matcherBaseDirectory = new TemporaryFolder("tasks-matcher-");
		using var sessionBaseDirectory = new TemporaryFolder("tasks-session-");

		string? file = FileOf(MatcherOf(ProblemFileLocationMode.Relative, matcherBaseDirectory.Path), "a.cs", sessionBaseDirectory.Path);

		Assert.AreEqual(LocalPath.Normalize(Path.Combine(matcherBaseDirectory.Path, "a.cs")), file);
	}

	[TestMethod]
	public void BaseDirectory_Unset_TakesTheFolderOfTheSession()
	{
		using var sessionBaseDirectory = new TemporaryFolder("tasks-session-");

		string? file = FileOf(MatcherOf(ProblemFileLocationMode.Relative), "a.cs", sessionBaseDirectory.Path);

		Assert.AreEqual(LocalPath.Normalize(Path.Combine(sessionBaseDirectory.Path, "a.cs")), file);
	}

	[GeneratedRegex(@"^(?<file>.+?): (?<message>.+)$", RegexOptions.CultureInvariant)]
	private static partial Regex FileAndMessage();

	[GeneratedRegex("(?<message>.+)")]
	private static partial Regex MessageOnly();
}
