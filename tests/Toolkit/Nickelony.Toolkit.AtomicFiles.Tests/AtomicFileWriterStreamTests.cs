using System.Text;

namespace Nickelony.Toolkit.AtomicFiles.Tests;

/// <summary>Covers the writer's stream entry point: content that a callback produces is staged, flushed and published like bytes.</summary>
[TestClass]
public sealed class AtomicFileWriterStreamTests
{
	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	private static string[] StagedFiles(TemporaryFolder temp) => Directory.GetFiles(temp.Path, "*.tmp");

	[TestMethod]
	public async Task WriteStreamAsync_PublishesWhatTheCallbackStreams()
	{
		using var temp = new TemporaryFolder();
		string destination = temp.GetFilePath("streamed.bin");
		byte[] content = Encoding.UTF8.GetBytes(new string('s', 300_000));

		AtomicWriteResult result = await new AtomicFileWriter().WriteStreamAsync(
			destination,
			async (stream, token) =>
			{
				using var source = new MemoryStream(content);
				await source.CopyToAsync(stream, token);
			},
			cancellationToken: Token
		);

		Assert.AreEqual(AtomicWriteOutcome.Written, result.Outcome);
		CollectionAssert.AreEqual(content, await File.ReadAllBytesAsync(destination, Token));
		Assert.IsEmpty(StagedFiles(temp));
	}

	[TestMethod]
	public async Task WriteStreamAsync_ReplacesAnExistingFileOnlyAfterTheCallbackReturns()
	{
		using var temp = new TemporaryFolder();
		string destination = temp.GetFilePath("destination.txt");
		await File.WriteAllTextAsync(destination, "original", Token);

		string? seenWhileStreaming = null;

		AtomicWriteResult result = await new AtomicFileWriter().WriteStreamAsync(
			destination,
			async (stream, token) =>
			{
				await stream.WriteAsync("new"u8.ToArray(), token);
				seenWhileStreaming = await File.ReadAllTextAsync(destination, token);
			},
			cancellationToken: Token
		);

		Assert.AreEqual(AtomicWriteOutcome.Written, result.Outcome);
		Assert.AreEqual("original", seenWhileStreaming);
		Assert.AreEqual("new", await File.ReadAllTextAsync(destination, Token));
	}

	[TestMethod]
	public async Task WriteStreamAsync_WhenTheCallbackThrowsAnIOException_FailsAndKeepsTheOldFileAndRemovesTheStagedFile()
	{
		using var temp = new TemporaryFolder();
		string destination = temp.GetFilePath("destination.txt");
		await File.WriteAllTextAsync(destination, "original", Token);

		AtomicWriteResult result = await new AtomicFileWriter().WriteStreamAsync(
			destination,
			async (stream, token) =>
			{
				await stream.WriteAsync("partial"u8.ToArray(), token);
				throw new IOException("The source broke.");
			},
			cancellationToken: Token
		);

		Assert.AreEqual(AtomicWriteOutcome.Failed, result.Outcome);
		Assert.AreEqual("The source broke.", result.Exception?.Message);
		Assert.AreEqual("original", await File.ReadAllTextAsync(destination, Token));
		Assert.IsEmpty(StagedFiles(temp));
	}

	[TestMethod]
	public async Task WriteStreamAsync_ACallbackFaultWithTheCodeOfAnUnmovedReplacement_PublishesNothing()
	{
		const int UnableToMoveReplacement = unchecked((int)0x80070498);

		using var temp = new TemporaryFolder();
		string destination = temp.GetFilePath("created.txt");

		// The code is the one that a replace reports when it left the staged file unmoved, and a free destination with a staged file
		// beside it looks the same, but the content is partial, so the write fails instead of moving the staged file into place.
		AtomicWriteResult result = await new AtomicFileWriter().WriteStreamAsync(
			destination,
			async (stream, token) =>
			{
				await stream.WriteAsync("partial"u8.ToArray(), token);
				throw new IOException("The source broke.", UnableToMoveReplacement);
			},
			cancellationToken: Token
		);

		Assert.AreEqual(AtomicWriteOutcome.Failed, result.Outcome);
		Assert.AreEqual("The source broke.", result.Exception?.Message);
		Assert.IsFalse(File.Exists(destination));
		Assert.IsEmpty(StagedFiles(temp));
	}

	[TestMethod]
	public async Task WriteStreamAsync_WhenTheCallbackThrowsAnotherException_PropagatesItAndRemovesTheStagedFile()
	{
		using var temp = new TemporaryFolder();
		string destination = temp.GetFilePath("destination.txt");

		var exception = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
			new AtomicFileWriter().WriteStreamAsync(destination, (_, _) => throw new InvalidOperationException("bug"), cancellationToken: Token)
		);

		Assert.AreEqual("bug", exception.Message);
		Assert.IsFalse(File.Exists(destination));
		Assert.IsEmpty(StagedFiles(temp));
	}

	[TestMethod]
	public async Task WriteStreamAsync_WhenTheTokenIsCanceledDuringTheCallback_EndsAsCanceledAndRemovesTheStagedFile()
	{
		using var temp = new TemporaryFolder();
		string destination = temp.GetFilePath("destination.txt");
		await File.WriteAllTextAsync(destination, "original", Token);
		using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);

		AtomicWriteResult result = await new AtomicFileWriter().WriteStreamAsync(
			destination,
			async (stream, token) =>
			{
				await stream.WriteAsync("partial"u8.ToArray(), token);
				await cancellation.CancelAsync();
				token.ThrowIfCancellationRequested();
			},
			cancellationToken: cancellation.Token
		);

		Assert.AreEqual(AtomicWriteOutcome.Canceled, result.Outcome);
		Assert.AreEqual("original", await File.ReadAllTextAsync(destination, Token));
		Assert.IsEmpty(StagedFiles(temp));
	}

	[TestMethod]
	public async Task WriteStreamAsync_WithALastWriteTime_StampsThePublishedFile()
	{
		using var temp = new TemporaryFolder();
		string destination = temp.GetFilePath("stamped.txt");
		await File.WriteAllTextAsync(destination, "original", Token);
		var stamp = new DateTime(2020, 5, 17, 8, 30, 0, DateTimeKind.Utc);

		AtomicWriteResult result = await new AtomicFileWriter().WriteStreamAsync(
			destination,
			(stream, token) => stream.WriteAsync("new"u8.ToArray(), token).AsTask(),
			new AtomicWriteOptions { LastWriteTimeUtc = stamp },
			Token
		);

		Assert.AreEqual(AtomicWriteOutcome.Written, result.Outcome);
		Assert.AreEqual(stamp, File.GetLastWriteTimeUtc(destination));
	}

	[TestMethod]
	public async Task WriteStreamAsync_WithANullCallback_Throws()
	{
		using var temp = new TemporaryFolder();

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() =>
			new AtomicFileWriter().WriteStreamAsync(temp.GetFilePath("x.txt"), null!, cancellationToken: Token)
		);
	}
}
