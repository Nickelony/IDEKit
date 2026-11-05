using Nickelony.CodeKit.Documents.FileSystem;
using static Nickelony.CodeKit.Documents.Tests.FileSystemTestHelpers;

namespace Nickelony.CodeKit.Documents.Tests;

public sealed partial class LocalDocumentFileSystemTests
{
	[TestMethod]
	public async Task LocalDocumentFileSystem_WriteFileAsync_DestinationIsAFileLink_ReplacesTheLinkAndLeavesTheTarget()
	{
		using var temp = new TemporaryDirectory();

		string target = Path.Combine(temp.Path, "target.txt");
		string link = Path.Combine(temp.Path, "link.txt");

		File.WriteAllText(target, "target");

		if (!TryCreateFileLink(link, target))
			Assert.Inconclusive("The session may not create a symbolic link to a file.");

		var fileSystem = new LocalDocumentFileSystem();
		FileStamp expected = await fileSystem.CaptureStampAsync(link, CancellationToken.None);

		FileReplacementResult result = await fileSystem.WriteFileAsync(
			destinationPath: link,
			content: "replacement"u8.ToArray(),
			expectedStamp: expected,
			cancellationToken: CancellationToken.None
		);

		Assert.AreEqual(FileReplacementOutcome.Replaced, result.Outcome);
		Assert.AreEqual("target", File.ReadAllText(target), "The write must not reach the file that the link points to.");
		Assert.AreEqual("replacement", File.ReadAllText(link));
		Assert.IsNull(new FileInfo(link).LinkTarget, "The write publishes a regular file under the name of the link.");
	}

	[TestMethod]
	public async Task LocalDocumentFileSystem_MoveAsync_SourceIsAFileLink_MovesTheLinkAndLeavesTheTarget()
	{
		using var temp = new TemporaryDirectory();

		string target = Path.Combine(temp.Path, "target.txt");
		string link = Path.Combine(temp.Path, "link.txt");
		string moved = Path.Combine(temp.Path, "moved.txt");

		File.WriteAllText(target, "target");

		if (!TryCreateFileLink(link, target))
			Assert.Inconclusive("The session may not create a symbolic link to a file.");

		var fileSystem = new LocalDocumentFileSystem();
		FileStamp expected = await fileSystem.CaptureStampAsync(link, CancellationToken.None);

		FileMoveResult result = await fileSystem.MoveAsync(
			sourcePath: link,
			destinationPath: moved,
			expectedSourceStamp: expected,
			cancellationToken: CancellationToken.None
		);

		Assert.AreEqual(FileMoveOutcome.Moved, result.Outcome);
		Assert.IsFalse(new FileInfo(link).Exists);
		Assert.AreEqual("target", File.ReadAllText(target), "The move must leave the file that the link points to where it was.");
		Assert.IsNotNull(new FileInfo(moved).LinkTarget, "The move carries the link, not the file behind it.");
	}

	[TestMethod]
	public async Task LocalDocumentFileSystem_MoveDirectoryAsync_SourceIsADirectoryLink_MovesTheLinkAndLeavesTheTarget()
	{
		using var temp = new TemporaryDirectory();

		string target = Path.Combine(temp.Path, "target");
		string link = Path.Combine(temp.Path, "link");
		string moved = Path.Combine(temp.Path, "moved");

		Directory.CreateDirectory(target);
		File.WriteAllText(Path.Combine(target, "inner.txt"), "inner");

		if (!TryCreateDirectoryLink(link, target))
			Assert.Inconclusive("The session may create neither a symbolic link nor a junction.");

		var fileSystem = new LocalDocumentFileSystem();

		FileMoveResult result = await fileSystem.MoveDirectoryAsync(link, moved, CancellationToken.None);

		Assert.AreEqual(FileMoveOutcome.Moved, result.Outcome);
		Assert.IsFalse(Directory.Exists(link));

		Assert.AreEqual(
			"inner",
			File.ReadAllText(Path.Combine(target, "inner.txt")),
			"The move must leave the directory that the link points to where it was."
		);

		Assert.IsNotNull(new DirectoryInfo(moved).LinkTarget, "The move carries the link, not the directory behind it.");
		Assert.AreEqual("inner", File.ReadAllText(Path.Combine(moved, "inner.txt")));
	}
}
