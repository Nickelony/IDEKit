using Nickelony.Toolkit.AtomicFiles;

namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>Covers how a failed write of an icon target reaches the caller.</summary>
[TestClass]
public sealed class TargetFileWriterTests
{
	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	[TestMethod]
	public async Task WriteAsync_WhenTheReplaceHasAnUnknownEffect_ThrowsAnAtomicWriteExceptionThatNamesThePath()
	{
		using var temp = new TemporaryFolder("icons-target-");
		string path = temp.GetFilePath("tomb4.exe");
		await File.WriteAllTextAsync(path, "old", Token);

		// An I/O error that the writer does not classify, so whether the replace took effect is not known.
		var primitives = new AtomicFilePrimitives { ReplaceFile = (_, _, _) => throw new IOException("The replace failed.") };

		var exception = await Assert.ThrowsExactlyAsync<AtomicWriteException>(() =>
			TargetFileWriter.WriteAsync(
				path,
				content: "new"u8.ToArray(),
				cancellationToken: Token,
				mode: AtomicWriteMode.ReplaceExisting,
				writer: new AtomicFileWriter(primitives)
			)
		);

		Assert.AreEqual(AtomicWriteOutcome.PublishStateUnknown, exception.Outcome);
		Assert.AreEqual(path, exception.DestinationPath);

		StringAssert.Contains(exception.Message, path);

		Assert.IsInstanceOfType<IOException>(exception.InnerException);

		Assert.AreEqual("old", await File.ReadAllTextAsync(path, Token));
	}

	[TestMethod]
	public async Task WriteAsync_OfAMissingFileInReplaceExistingMode_RethrowsTheFileNotFoundExceptionAsItIs()
	{
		using var temp = new TemporaryFolder("icons-target-");
		string path = temp.GetFilePath("missing.exe");

		var exception = await Assert.ThrowsAsync<FileNotFoundException>(() =>
			TargetFileWriter.WriteAsync(path, content: "new"u8.ToArray(), cancellationToken: Token, mode: AtomicWriteMode.ReplaceExisting)
		);

		Assert.IsNotInstanceOfType<AtomicWriteException>(exception);

		Assert.IsFalse(File.Exists(path));
	}
}
