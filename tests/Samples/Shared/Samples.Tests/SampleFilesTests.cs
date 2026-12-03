using System.IO;
using Nickelony.Toolkit.TextDiff;

#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>Covers the starter files that the sample writes into a new folder.</summary>
[TestClass]
public sealed class SampleFilesTests
{
	[TestMethod]
	public void Constructor_WritesTheProjectThatMakesTheCSharpFileACompilation()
	{
		using var directory = new TemporaryFolder("sample-");

		var files = new SampleFiles(directory.Path);
		string project = File.ReadAllText(Path.Combine(files.RootFolderPath, SampleFiles.CSharpProjectFileName));

		Assert.IsTrue(File.Exists(files.CSharpPath));
		Assert.Contains("<Project Sdk=\"Microsoft.NET.Sdk\">", project);
		Assert.Contains("<TargetFramework>net" + Environment.Version.Major + ".0</TargetFramework>", project);
	}

	[TestMethod]
	public void Constructor_WritesThreeVersionsOfOneTextThatMergeIntoTwoConflicts()
	{
		using var directory = new TemporaryFolder("sample-");

		var files = new SampleFiles(directory.Path);
		string folder = Path.Combine(files.RootFolderPath, "merge");

		MergeResult merged = ThreeWayMerger.Merge(
			File.ReadAllText(Path.Combine(folder, "base.txt")),
			File.ReadAllText(Path.Combine(folder, "current.txt")),
			File.ReadAllText(Path.Combine(folder, "incoming.txt"))
		);

		Assert.HasCount(2, merged.Conflicts);
		Assert.IsTrue(merged.Segments.Any(segment => segment.Kind == MergeSegmentKind.ChangedByCurrent));
		Assert.IsTrue(merged.Segments.Any(segment => segment.Kind == MergeSegmentKind.ChangedByIncoming));
		Assert.IsTrue(merged.Segments.Any(segment => segment.Kind == MergeSegmentKind.ChangedByBoth));
	}

	[TestMethod]
	public void Constructor_ForAFolderOfTheUsersOwn_WritesNoProject()
	{
		using var directory = new TemporaryFolder("sample-");

		var files = new SampleFiles(directory.Path, writeStarterFiles: false);

		Assert.IsFalse(File.Exists(Path.Combine(files.RootFolderPath, SampleFiles.CSharpProjectFileName)));
	}

	[TestMethod]
	public void Constructor_KeepsAProjectThatTheFolderAlreadyHas()
	{
		using var directory = new TemporaryFolder("sample-");
		string projectPath = Path.Combine(directory.Path, SampleFiles.CSharpProjectFileName);

		File.WriteAllText(projectPath, "<Project />");

		_ = new SampleFiles(directory.Path);

		Assert.AreEqual("<Project />", File.ReadAllText(projectPath));
	}
}
