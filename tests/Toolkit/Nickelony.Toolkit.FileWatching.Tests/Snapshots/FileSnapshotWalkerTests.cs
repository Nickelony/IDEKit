using System.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;

namespace Nickelony.Toolkit.FileWatching.Tests;

[TestClass]
public sealed class FileSnapshotWalkerTests
{
	private static FileSnapshotWalker CreateWalker(string root, params FileWatchSpecification[] specifications) =>
		CreateWalker(root, TestPaths.PathComparison, specifications);

	private static FileSnapshotWalker CreateWalker(
		string root,
		LocalPathComparisonPolicy pathComparison,
		params FileWatchSpecification[] specifications
	)
	{
		return new(
			rootFolderPath: LocalPath.Normalize(root),
			watchSpecifications: specifications,
			pathComparison,
			logger: NullLogger.Instance
		);
	}

	[TestMethod]
	public void Walk_ForAMissingRoot_ReturnsAnEmptySnapshot()
	{
		string missingRoot = Path.Combine(Path.GetTempPath(), "SnapshotWalker_" + Guid.NewGuid().ToString("N"));
		FileSnapshotWalker walker = CreateWalker(missingRoot, new FileWatchSpecification("*.txt", IncludeSubdirectories: true));

		Assert.IsFalse(walker.RootExists());
		Assert.IsEmpty(walker.Walk(CancellationToken.None));
	}

	[TestMethod]
	public void Walk_WithACanceledToken_Throws()
	{
		using var folder = new TemporaryDirectory("SnapshotWalker_");
		using var source = new CancellationTokenSource();

		File.WriteAllText(Path.Combine(folder.Path, "root.txt"), "one");

		FileSnapshotWalker walker = CreateWalker(folder.Path, new FileWatchSpecification("*.txt", IncludeSubdirectories: true));

		source.Cancel();

		Assert.ThrowsExactly<OperationCanceledException>(() => walker.Walk(source.Token));
	}

	[TestMethod]
	public void Walk_ReadsTheFilesTheSpecificationsSelectAndNothingElse()
	{
		using var folder = new TemporaryDirectory("SnapshotWalker_");

		string nested = Path.Combine(folder.Path, "Nested");
		Directory.CreateDirectory(nested);

		File.WriteAllText(Path.Combine(folder.Path, "root.txt"), "one");
		File.WriteAllText(Path.Combine(nested, "nested.txt"), "two");
		File.WriteAllText(Path.Combine(folder.Path, "other.md"), "three");

		FileSnapshotWalker walker = CreateWalker(folder.Path, new FileWatchSpecification("*.txt", IncludeSubdirectories: true));

		Dictionary<string, FileSnapshotEntry> snapshot = walker.Walk(CancellationToken.None);

		Assert.HasCount(2, snapshot);
		Assert.IsTrue(snapshot.ContainsKey(LocalPath.Normalize(Path.Combine(folder.Path, "root.txt"))));
		Assert.IsTrue(snapshot.ContainsKey(LocalPath.Normalize(Path.Combine(nested, "nested.txt"))));
	}

	[TestMethod]
	public void Walk_ReportsTheLengthAndLastWriteTimeThatFileInfoReports()
	{
		using var folder = new TemporaryDirectory("SnapshotWalker_");

		string nested = Path.Combine(folder.Path, "Nested");
		Directory.CreateDirectory(nested);

		string rootFile = Path.Combine(folder.Path, "root.txt");
		string nestedFile = Path.Combine(nested, "nested.txt");

		File.WriteAllText(rootFile, "return 1");
		File.WriteAllText(nestedFile, "return 12345");

		File.SetLastWriteTimeUtc(nestedFile, DateTime.UtcNow.AddDays(-3));

		FileSnapshotWalker walker = CreateWalker(folder.Path, new FileWatchSpecification("*.txt", IncludeSubdirectories: true));

		Dictionary<string, FileSnapshotEntry> snapshot = walker.Walk(CancellationToken.None);

		Assert.HasCount(2, snapshot);

		foreach ((string path, FileSnapshotEntry entry) in snapshot)
		{
			var fileInfo = new FileInfo(path);

			Assert.IsFalse(entry.IsDirectory);
			Assert.AreEqual(fileInfo.Length, entry.Length);
			Assert.AreEqual(fileInfo.LastWriteTimeUtc.Ticks, entry.LastWriteUtcTicks);
			Assert.IsTrue(FileSnapshotWalker.TryCreateEntry(path, out FileSnapshotEntry statted));
			Assert.AreEqual(statted, entry, "A walked entry equals the entry a single-path read produces.");
		}
	}

	[TestMethod]
	public void Walk_ForANonRecursiveSpecification_SkipsSubdirectories()
	{
		using var folder = new TemporaryDirectory("SnapshotWalker_");

		string nested = Path.Combine(folder.Path, "Nested");
		Directory.CreateDirectory(nested);

		File.WriteAllText(Path.Combine(folder.Path, "root.txt"), "one");
		File.WriteAllText(Path.Combine(nested, "nested.txt"), "two");

		FileSnapshotWalker walker = CreateWalker(folder.Path, new FileWatchSpecification("*.txt", IncludeSubdirectories: false));

		Dictionary<string, FileSnapshotEntry> snapshot = walker.Walk(CancellationToken.None);

		Assert.AreEqual(LocalPath.Normalize(Path.Combine(folder.Path, "root.txt")), Assert.ContainsSingle(snapshot.Keys));
	}

	[TestMethod]
	public void Walk_WithACaseSensitivePolicy_SelectsOnlyTheFilesWhoseNameMatchesInCase()
	{
		using var folder = new TemporaryDirectory("SnapshotWalker_");

		File.WriteAllText(Path.Combine(folder.Path, "lower.cs"), "one");
		File.WriteAllText(Path.Combine(folder.Path, "upper.CS"), "two");

		FileSnapshotWalker walker = CreateWalker(
			folder.Path,
			LocalPathComparisonPolicy.CaseSensitive,
			new FileWatchSpecification("*.CS", IncludeSubdirectories: false)
		);

		Dictionary<string, FileSnapshotEntry> snapshot = walker.Walk(CancellationToken.None);

		Assert.AreEqual(LocalPath.Normalize(Path.Combine(folder.Path, "upper.CS")), Assert.ContainsSingle(snapshot.Keys));
	}

	[TestMethod]
	public void Walk_WithACaseInsensitivePolicy_SelectsTheFilesWhateverTheirCasing()
	{
		using var folder = new TemporaryDirectory("SnapshotWalker_");

		File.WriteAllText(Path.Combine(folder.Path, "lower.cs"), "one");
		File.WriteAllText(Path.Combine(folder.Path, "upper.CS"), "two");

		FileSnapshotWalker walker = CreateWalker(
			folder.Path,
			LocalPathComparisonPolicy.CaseInsensitive,
			new FileWatchSpecification("*.CS", IncludeSubdirectories: false)
		);

		Assert.HasCount(2, walker.Walk(CancellationToken.None));
	}

	[TestMethod]
	public void Walk_WithTheFilterStarDotStar_SelectsAFileWithoutAnExtension()
	{
		using var folder = new TemporaryDirectory("SnapshotWalker_");

		File.WriteAllText(Path.Combine(folder.Path, "README"), "one");
		File.WriteAllText(Path.Combine(folder.Path, "notes.txt"), "two");

		FileSnapshotWalker walker = CreateWalker(folder.Path, new FileWatchSpecification("*.*", IncludeSubdirectories: false));

		Assert.HasCount(2, walker.Walk(CancellationToken.None));
	}

	[TestMethod]
	[DataRow("*.txt")]
	[DataRow("target.txt")]
	public void Walk_DoesNotEnterAFolderLinkAndReadsTheFilesBehindItOnce(string filter)
	{
		using var folder = new TemporaryDirectory("SnapshotWalker_");

		string target = Path.Combine(folder.Path, "target");
		Directory.CreateDirectory(target);

		File.WriteAllText(Path.Combine(target, "target.txt"), "one");

		if (!TestLinks.TryCreateFolderLink(Path.Combine(folder.Path, "link"), target))
			Assert.Inconclusive("The session may create neither a symbolic link nor a junction.");

		FileSnapshotWalker walker = CreateWalker(folder.Path, new FileWatchSpecification(filter, IncludeSubdirectories: true));

		Assert.AreEqual(LocalPath.Normalize(Path.Combine(target, "target.txt")), Assert.ContainsSingle(walker.Walk(CancellationToken.None).Keys));
	}

	[TestMethod]
	public void Walk_SkipsALinkToAFile()
	{
		using var folder = new TemporaryDirectory("SnapshotWalker_");

		string target = Path.Combine(folder.Path, "target.txt");
		File.WriteAllText(target, "one");

		if (!TestLinks.TryCreateFileLink(Path.Combine(folder.Path, "link.txt"), target))
			Assert.Inconclusive("The session may not create a symbolic link.");

		FileSnapshotWalker walker = CreateWalker(folder.Path, new FileWatchSpecification("*.txt", IncludeSubdirectories: true));

		Assert.AreEqual(LocalPath.Normalize(target), Assert.ContainsSingle(walker.Walk(CancellationToken.None).Keys));
	}

	[TestMethod]
	public void TryCreateEntry_FingerprintsTheContentOfAFile()
	{
		using var folder = new TemporaryDirectory("SnapshotWalker_");

		string first = LocalPath.Normalize(Path.Combine(folder.Path, "first.txt"));
		string second = LocalPath.Normalize(Path.Combine(folder.Path, "second.txt"));

		File.WriteAllText(first, "return 1");
		File.WriteAllText(second, "return 2");

		Assert.IsTrue(FileSnapshotWalker.TryCreateEntry(first, out FileSnapshotEntry firstEntry));
		Assert.IsTrue(FileSnapshotWalker.TryCreateEntry(second, out FileSnapshotEntry secondEntry));

		Assert.IsFalse(firstEntry.IsDirectory);
		Assert.AreEqual(firstEntry.Length, secondEntry.Length);
		Assert.AreNotEqual(firstEntry.ContentFingerprint, secondEntry.ContentFingerprint);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void TryCreateEntry_ForAFileHeldOpenForWriting_ReturnsTheEntry()
	{
		using var folder = new TemporaryDirectory("SnapshotWalker_");

		string path = LocalPath.Normalize(Path.Combine(folder.Path, "held.txt"));

		File.WriteAllText(path, "return 1");

		using var writer = new FileStream(path, mode: FileMode.Open, access: FileAccess.Write, share: FileShare.Read);

		Assert.IsTrue(FileSnapshotWalker.TryCreateEntry(path, out FileSnapshotEntry entry));
		Assert.IsFalse(entry.IsDirectory);
		Assert.AreEqual(8, entry.Length);
	}

	[TestMethod]
	public void TryCreateEntry_ForAMissingPath_ReturnsFalse() =>
		Assert.IsFalse(FileSnapshotWalker.TryCreateEntry(LocalPath.Normalize(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))), out _));

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void TryCreateEntry_ForADirectoryJunction_ReturnsFalse()
	{
		using var folder = new TemporaryDirectory("SnapshotWalker_");

		string target = Path.Combine(folder.Path, "target");
		string junction = Path.Combine(folder.Path, "junction");

		Directory.CreateDirectory(target);

		// A junction needs no privilege, unlike a symbolic link.
		using Process mklink =
			Process.Start(
				new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{junction}\" \"{target}\"")
				{
					CreateNoWindow = true,
					UseShellExecute = false,
					RedirectStandardOutput = true,
				}
			) ?? throw new InvalidOperationException("mklink did not start.");

		mklink.WaitForExit();

		Assert.AreEqual(0, mklink.ExitCode);
		Assert.IsTrue(FileSnapshotWalker.TryCreateEntry(LocalPath.Normalize(target), out _));
		Assert.IsFalse(FileSnapshotWalker.TryCreateEntry(LocalPath.Normalize(junction), out _), "A reparse point is never tracked.");

		Directory.Delete(junction);
	}

	[TestMethod]
	public void IsPathMissing_DistinguishesAnExistingPathFromAMissingOne()
	{
		using var folder = new TemporaryDirectory("SnapshotWalker_");

		string existing = LocalPath.Normalize(Path.Combine(folder.Path, "existing.txt"));
		File.WriteAllText(existing, "return 1");

		Assert.IsFalse(FileSnapshotWalker.IsPathMissing(existing));
		Assert.IsTrue(FileSnapshotWalker.IsPathMissing(LocalPath.Normalize(Path.Combine(folder.Path, "missing.txt"))));
	}
}
