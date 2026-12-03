using System.Diagnostics;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.FileEnumeration.Tests;

/// <summary>
/// Covers the walk of a root: which files it returns, what it skips, and how it ends on a missing folder
/// or a canceled token.
/// </summary>
[TestClass]
public sealed class FileTreeWalkerTests
{
	private static string[] Walk(FolderTestHost host, params string[] excludeGlobs)
	{
		return
		[
			.. FileTreeWalker
				.EnumerateFiles(
					folderPath: host.Root,
					rootFolderPath: host.Root,
					pathFilter: new PathGlobFilter(excludeGlobs, FolderTestHost.PathComparison),
					cancellationToken: CancellationToken.None
				)
				.Order(StringComparer.Ordinal),
		];
	}

	[TestMethod]
	public void EnumerateFiles_ANullArgument_ThrowsBeforeTheEnumerationStarts()
	{
		var filter = new PathGlobFilter([], FolderTestHost.PathComparison);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			FileTreeWalker.EnumerateFiles(folderPath: null!, rootFolderPath: "root", filter, cancellationToken: CancellationToken.None)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			FileTreeWalker.EnumerateFiles(folderPath: "directory", rootFolderPath: null!, filter, cancellationToken: CancellationToken.None)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			FileTreeWalker.EnumerateFiles(folderPath: "directory", rootFolderPath: "root", pathFilter: null!, cancellationToken: CancellationToken.None)
		);
	}

	[TestMethod]
	public void EnumerateFiles_ReturnsEveryFileBelowTheFolder()
	{
		using var host = new FolderTestHost();

		string[] expected = [host.Write("a.txt"), host.Write("sub/b.txt"), host.Write("sub/deep/c.txt")];

		Assert.AreSequenceEqual(expected.Order(StringComparer.Ordinal), Walk(host));
	}

	[TestMethod]
	public void EnumerateFiles_IncludesHiddenFiles()
	{
		using var host = new FolderTestHost();
		string path = host.Write(".hidden");

		File.SetAttributes(path, FileAttributes.Hidden);

		Assert.AreSequenceEqual([path], Walk(host));
	}

	[TestMethod]
	public void EnumerateFiles_ANameGlob_SkipsTheFolderAndEverythingBelowIt()
	{
		using var host = new FolderTestHost();

		host.Write("bin/a.dll");
		host.Write("src/bin/deep/b.dll");

		string kept = host.Write("src/c.cs");

		Assert.AreSequenceEqual([kept], Walk(host, "bin"));
	}

	[TestMethod]
	public void EnumerateFiles_AFileGlob_SkipsMatchingFilesOnly()
	{
		using var host = new FolderTestHost();

		host.Write("a.tmp");
		host.Write("sub/b.tmp");

		string[] kept = [host.Write("a.cs"), host.Write("sub/b.cs")];

		Assert.AreSequenceEqual(kept.Order(StringComparer.Ordinal), Walk(host, "*.tmp"));
	}

	[TestMethod]
	public void EnumerateFiles_APathGlob_SkipsThatFolderOnly()
	{
		using var host = new FolderTestHost();

		host.Write("docs/build/a.html");
		string[] kept = [host.Write("build/b.html"), host.Write("docs/c.md")];

		Assert.AreSequenceEqual(kept.Order(StringComparer.Ordinal), Walk(host, "docs/build"));
	}

	[TestMethod]
	[DataRow("**/bin/**", "keep.cs|obj/d.dll|src/docs/build/e.html|src/obj/c.dll|docs/build/f.html")]
	[DataRow("src/**/obj", "keep.cs|bin/a.dll|obj/d.dll|src/bin/b.dll|src/docs/build/e.html|docs/build/f.html")]
	[DataRow("**/docs/build", "keep.cs|bin/a.dll|obj/d.dll|src/bin/b.dll|src/obj/c.dll")]
	[DataRow("bin", "keep.cs|obj/d.dll|src/docs/build/e.html|src/obj/c.dll|docs/build/f.html")]
	public void EnumerateFiles_AGlobWithTheAnyDepthSegment_SkipsTheFoldersItNames(string glob, string expectedList)
	{
		using var host = new FolderTestHost();
		string[] files = ["bin/a.dll", "src/bin/b.dll", "src/obj/c.dll", "obj/d.dll", "src/docs/build/e.html", "docs/build/f.html", "keep.cs"];

		foreach (string file in files)
			host.Write(file);

		string[] expected = [.. expectedList.Split('|').Select(host.PathOf).Order(StringComparer.Ordinal)];

		Assert.AreSequenceEqual(expected, Walk(host, glob));
	}

	[TestMethod]
	public void EnumerateFiles_AFolderBelowTheRoot_ListsOnlyItsFiles()
	{
		using var host = new FolderTestHost();

		host.Write("a.txt");
		string inner = host.Write("sub/b.txt");

		string[] files =
		[
			.. FileTreeWalker.EnumerateFiles(
				folderPath: host.PathOf("sub"),
				rootFolderPath: host.Root,
				pathFilter: new PathGlobFilter([], FolderTestHost.PathComparison),
				cancellationToken: CancellationToken.None
			),
		];

		Assert.AreSequenceEqual([inner], files);
	}

	[TestMethod]
	public void EnumerateFiles_AFolderThatDoesNotExist_ListsNothing()
	{
		using var host = new FolderTestHost();

		Assert.IsEmpty(
			FileTreeWalker.EnumerateFiles(
				folderPath: host.PathOf("missing"),
				rootFolderPath: host.Root,
				pathFilter: new PathGlobFilter([], FolderTestHost.PathComparison),
				cancellationToken: CancellationToken.None
			)
		);
	}

	[TestMethod]
	public void EnumerateFiles_AFilterThatIgnoresCase_PlacesTheFilesBelowARootSpelledInAnotherCase()
	{
		using var host = new FolderTestHost();

		string path = host.Write("sub/a.txt");

		string[] files =
		[
			.. FileTreeWalker.EnumerateFiles(
				folderPath: host.Root,
				rootFolderPath: host.Root.ToUpperInvariant(),
				pathFilter: new PathGlobFilter([], LocalPathComparisonPolicy.CaseInsensitive),
				cancellationToken: CancellationToken.None
			),
		];

		Assert.AreSequenceEqual([path], files);
	}

	[TestMethod]
	public void EnumerateFiles_AFilterThatKeepsCase_SkipsTheFilesOfAFolderItCannotPlaceBelowTheRootWithoutThrowing()
	{
		using var host = new FolderTestHost();

		host.Write("sub/a.txt");

		Assert.IsEmpty(
			FileTreeWalker.EnumerateFiles(
				folderPath: host.Root,
				rootFolderPath: host.Root.ToUpperInvariant(),
				pathFilter: new PathGlobFilter([], LocalPathComparisonPolicy.CaseSensitive),
				cancellationToken: CancellationToken.None
			)
		);
	}

	[TestMethod]
	public void EnumerateFiles_ACanceledToken_Throws()
	{
		using var host = new FolderTestHost();
		using var source = new CancellationTokenSource();

		host.Write("a.txt");
		source.Cancel();

		Assert.ThrowsExactly<OperationCanceledException>(() =>
			FileTreeWalker
				.EnumerateFiles(
					folderPath: host.Root,
					rootFolderPath: host.Root,
					pathFilter: new PathGlobFilter([], FolderTestHost.PathComparison),
					cancellationToken: source.Token
				)
				.ToList()
		);
	}

	[TestMethod]
	public void EnumerateFiles_ALinkToAFolder_IsNotEntered()
	{
		using var host = new FolderTestHost();
		string target = host.Write("real/a.txt");

		if (!TryCreateFolderLink(host.PathOf("link"), Path.GetDirectoryName(target)!))
			Assert.Inconclusive("The session may create neither a symbolic link nor a junction.");

		Assert.AreSequenceEqual([target], Walk(host));
	}

	// A symbolic link needs a privilege on Windows, whereas a junction does not.
	private static bool TryCreateFolderLink(string link, string target)
	{
		try
		{
			Directory.CreateSymbolicLink(link, target);
			return true;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
		{
			if (!OperatingSystem.IsWindows())
				return false;
		}

		using var process = Process.Start(
			new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"")
			{
				CreateNoWindow = true,
				UseShellExecute = false,
				RedirectStandardOutput = true,
			}
		);

		process?.WaitForExit();

		return process?.ExitCode == 0 && Directory.Exists(link);
	}
}
