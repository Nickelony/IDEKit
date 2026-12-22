namespace Nickelony.Toolkit.FileOperations.Tests;

/// <summary>
/// Runs the service on the real disk, where read-only files and locked files change what a step can do.
/// </summary>
[TestClass]
public sealed class FileOperationServiceDiskTests
{
	private static string Combine(string folder, string name) => LocalPath.Normalize(Path.Combine(folder, name));

	[TestMethod]
	public async Task DeleteAsync_OfAFolderWithAReadOnlyFile_RemovesTheFolderAndCompletes()
	{
		using TemporaryFolder directory = new("fileops-");
		string folder = Combine(directory.Path, "d");
		_ = Directory.CreateDirectory(Path.Combine(folder, "sub"));

		File.WriteAllText(Path.Combine(folder, "a.txt"), "a");
		ReadOnlyTestHelpers.Create(Path.Combine(folder, "sub", "ro.txt"), "ro");

		FileOperationService service = new(LocalWritableFileTreeFileSystem.Instance);
		int changes = 0;

		service.FoldersChanged += (_, _) => changes++;

		try
		{
			FileOperationResult result = await service.DeleteAsync([folder], cancellationToken: CancellationToken.None);

			Assert.AreEqual(FileOperationOutcome.Completed, result.Outcome);
			Assert.IsFalse(Directory.Exists(folder));
			Assert.AreEqual(1, changes);
		}
		finally
		{
			ReadOnlyTestHelpers.ClearBelow(directory.Path);
		}
	}

	[TestMethod]
	public async Task UndoAsync_OfACopyOfAFolderWithAReadOnlyFile_RemovesTheCopy()
	{
		using TemporaryFolder directory = new("fileops-");
		string folder = Combine(directory.Path, "d");
		_ = Directory.CreateDirectory(folder);

		File.WriteAllText(Path.Combine(folder, "a.txt"), "a");
		ReadOnlyTestHelpers.Create(Path.Combine(folder, "ro.txt"), "ro");

		FileOperationService service = new(LocalWritableFileTreeFileSystem.Instance);

		try
		{
			FileOperationResult copy = await service.TransferAsync(
				sourcePaths: [folder],
				destinationFolderPath: directory.Path,
				mode: FileTransferMode.Copy,
				cancellationToken: CancellationToken.None
			);

			Assert.AreEqual(FileOperationOutcome.Completed, copy.Outcome);
			Assert.IsTrue(Directory.Exists(Combine(directory.Path, "d copy")));

			UndoResult undo = await service.History.UndoAsync();

			Assert.AreEqual(UndoOutcome.Applied, undo.Outcome);
			Assert.IsFalse(Directory.Exists(Combine(directory.Path, "d copy")));
			Assert.IsTrue(File.Exists(Path.Combine(folder, "ro.txt")));
		}
		finally
		{
			ReadOnlyTestHelpers.ClearBelow(directory.Path);
		}
	}

	[TestMethod]
	public async Task TransferAsync_OfAFolderCopyThatFailsHalfway_LeavesNoPartialFolderAndNoHistory()
	{
		if (!OperatingSystem.IsWindows())
			Assert.Inconclusive("Only Windows refuses to read a file that another handle holds exclusively.");

		using TemporaryFolder directory = new("fileops-");

		string source = Combine(directory.Path, "src");
		string target = Combine(directory.Path, "target");

		_ = Directory.CreateDirectory(source);
		_ = Directory.CreateDirectory(target);

		File.WriteAllText(Path.Combine(source, "a.txt"), "a");
		File.WriteAllText(Path.Combine(source, "z.txt"), "z");

		FileOperationService service = new(LocalWritableFileTreeFileSystem.Instance);

		using (new FileStream(path: Path.Combine(source, "z.txt"), mode: FileMode.Open, access: FileAccess.ReadWrite, share: FileShare.None))
		{
			FileOperationResult result = await service.TransferAsync(
				sourcePaths: [source],
				destinationFolderPath: target,
				mode: FileTransferMode.Copy,
				cancellationToken: CancellationToken.None
			);

			Assert.AreEqual(FileOperationOutcome.Failed, result.Outcome);
		}

		Assert.AreSequenceEqual([], Directory.GetFileSystemEntries(target));
		Assert.AreEqual(0, service.History.UndoSteps.Count);
	}

	[TestMethod]
	public async Task TransferAsync_OfAFolderCopyWithOverwrite_ReplacesTheFolderAsAMoveDoes()
	{
		foreach (FileTransferMode mode in new[] { FileTransferMode.Copy, FileTransferMode.Move })
		{
			using TemporaryFolder directory = new("fileops-");

			string source = Combine(Combine(directory.Path, "from"), "x");
			string target = Combine(directory.Path, "to");

			_ = Directory.CreateDirectory(source);
			_ = Directory.CreateDirectory(Combine(target, "x"));

			File.WriteAllText(Path.Combine(source, "new.txt"), "new");
			File.WriteAllText(Path.Combine(target, "x", "old-only.txt"), "old");

			FileOperationService service = new(
				LocalWritableFileTreeFileSystem.Instance,
				conflictResolver: new ScriptedConflictResolver(FileConflictPolicy.Overwrite)
			);

			FileOperationResult result = await service.TransferAsync(
				sourcePaths: [source],
				destinationFolderPath: target,
				mode,
				cancellationToken: CancellationToken.None
			);

			Assert.AreEqual(FileOperationOutcome.Completed, result.Outcome, $"{mode}: {result.Message}");

			string[] names = [.. Directory.EnumerateFiles(target, "*", SearchOption.AllDirectories).Select(Path.GetFileName).OfType<string>()];

			Assert.AreSequenceEqual(["new.txt"], names, $"{mode} must leave only the files of the source.");
		}
	}
}
