using System.Text;

namespace Nickelony.Lsp.Client.Tests;

[TestClass]
public sealed class FrameBoundedReadStreamTests
{
	public TestContext TestContext { get; set; } = null!;

	private static byte[] Frame(string body, string extraHeaders = "") =>
		Encoding.UTF8.GetBytes($"Content-Length: {Encoding.UTF8.GetByteCount(body)}\r\n{extraHeaders}\r\n{body}");

	private static async Task<byte[]> ReadAllAsync(Stream stream, int chunkLength, CancellationToken cancellationToken)
	{
		using var collected = new MemoryStream();
		byte[] chunk = new byte[chunkLength];

		int read;

		while ((read = await stream.ReadAsync(chunk.AsMemory(), cancellationToken).ConfigureAwait(false)) > 0)
			collected.Write(chunk, 0, read);

		return collected.ToArray();
	}

	[TestMethod]
	[DataRow(1)]
	[DataRow(7)]
	[DataRow(4096)]
	public async Task ReadAsync_FramesWithinTheBound_PassEveryByteThroughUnchanged(int chunkLength)
	{
		byte[] input = [.. Frame("{\"a\":1}"), .. Frame("{\"b\":22}", "Content-Type: application/vscode-jsonrpc; charset=utf-8\r\n"), .. Frame(string.Empty)];

		using var bounded = new FrameBoundedReadStream(new MemoryStream(input), maximum: 200);

		byte[] output = await ReadAllAsync(bounded, chunkLength, TestContext.CancellationToken).ConfigureAwait(false);

		CollectionAssert.AreEqual(input, output);
	}

	[TestMethod]
	public async Task ReadAsync_AFrameOfExactlyTheMaximum_Passes()
	{
		byte[] input = Frame("{\"exact\":true}");

		using var bounded = new FrameBoundedReadStream(new MemoryStream(input), maximum: input.Length);

		byte[] output = await ReadAllAsync(bounded, chunkLength: 5, TestContext.CancellationToken).ConfigureAwait(false);

		CollectionAssert.AreEqual(input, output);
	}

	[TestMethod]
	public async Task ReadAsync_AFrameOneByteOverTheMaximum_ThrowsBeforeTheContentIsRead()
	{
		byte[] input = Frame("{\"over\":true}");
		int headerLength = "Content-Length: 13\r\n\r\n".Length;

		using var inner = new MemoryStream(input);
		using var bounded = new FrameBoundedReadStream(inner, maximum: input.Length - 1);

		ServerOutputLimitException failure = await Assert
			.ThrowsExactlyAsync<ServerOutputLimitException>(async () =>
				await ReadAllAsync(bounded, chunkLength: 1, TestContext.CancellationToken).ConfigureAwait(false)
			)
			.ConfigureAwait(false);

		Assert.Contains(nameof(ServerOutputOptions.FrameBytesMaximum), failure.Message);
		Assert.Contains((input.Length - 1).ToString(System.Globalization.CultureInfo.InvariantCulture), failure.Message);
		Assert.AreEqual(headerLength, inner.Position, "The stream must stop at the end of the header block, before the content.");
	}

	[TestMethod]
	public async Task ReadAsync_AFrameThatAnnouncesMoreThanTheBound_ThrowsAfterTheOneReadThatCarriedTheHeader()
	{
		byte[] input = [.. Encoding.ASCII.GetBytes("Content-Length: 10000000\r\n\r\n"), .. new byte[100_000]];

		using var inner = new MemoryStream(input);
		using var bounded = new FrameBoundedReadStream(inner, maximum: 1000);

		byte[] buffer = new byte[4096];

		await Assert
			.ThrowsExactlyAsync<ServerOutputLimitException>(async () =>
				await bounded.ReadAsync(buffer.AsMemory(), TestContext.CancellationToken).ConfigureAwait(false)
			)
			.ConfigureAwait(false);

		Assert.IsLessThanOrEqualTo(buffer.Length, (int)inner.Position);
	}

	[TestMethod]
	public async Task ReadAsync_AHeaderNameInAnotherCaseAndAnotherHeaderBeforeIt_IsBoundedAsWell()
	{
		byte[] input = Encoding.ASCII.GetBytes("Content-Type: application/vscode-jsonrpc; charset=utf-8\r\ncontent-length:   5000\r\n\r\n");

		using var bounded = new FrameBoundedReadStream(new MemoryStream(input), maximum: 100);

		await Assert
			.ThrowsExactlyAsync<ServerOutputLimitException>(async () =>
				await ReadAllAsync(bounded, chunkLength: 3, TestContext.CancellationToken).ConfigureAwait(false)
			)
			.ConfigureAwait(false);
	}

	[TestMethod]
	public async Task ReadAsync_AHeaderBlockThatPassesTheBoundWithoutEnding_Throws()
	{
		using var bounded = new FrameBoundedReadStream(new MemoryStream(Encoding.ASCII.GetBytes(new string('h', 300))), maximum: 100);

		ServerOutputLimitException failure = await Assert
			.ThrowsExactlyAsync<ServerOutputLimitException>(async () =>
				await ReadAllAsync(bounded, chunkLength: 16, TestContext.CancellationToken).ConfigureAwait(false)
			)
			.ConfigureAwait(false);

		Assert.Contains("header block", failure.Message);
		Assert.Contains(nameof(ServerOutputOptions.FrameBytesMaximum), failure.Message);
	}

	[TestMethod]
	public async Task ReadAsync_ContentThatLooksLikeAHeader_IsNotParsed()
	{
		byte[] input = [.. Frame("Content-Length: 99999\r\n\r\n"), .. Frame("{}")];

		using var bounded = new FrameBoundedReadStream(new MemoryStream(input), maximum: 80);

		byte[] output = await ReadAllAsync(bounded, chunkLength: 11, TestContext.CancellationToken).ConfigureAwait(false);

		CollectionAssert.AreEqual(input, output);
	}

	[TestMethod]
	public async Task ReadAsync_AFramePastTheBound_HandsTheFailureToTheCallbackBeforeThrowing()
	{
		ServerOutputLimitException? received = null;

		using var bounded = new FrameBoundedReadStream(
			new MemoryStream(Encoding.ASCII.GetBytes("Content-Length: 500\r\n\r\n")),
			maximum: 100,
			limitExceeded: failure => received = failure
		);

		ServerOutputLimitException thrown = await Assert
			.ThrowsExactlyAsync<ServerOutputLimitException>(async () =>
				await ReadAllAsync(bounded, chunkLength: 64, TestContext.CancellationToken).ConfigureAwait(false)
			)
			.ConfigureAwait(false);

		Assert.AreSame(thrown, received);
	}

	[TestMethod]
	public void Read_FramesWithinTheBound_PassThroughTheSynchronousPath()
	{
		byte[] input = Frame("{\"sync\":true}");

		using var bounded = new FrameBoundedReadStream(new MemoryStream(input), maximum: input.Length);

		byte[] output = new byte[input.Length];
		int read = bounded.Read(output, 0, output.Length);

		Assert.AreEqual(input.Length, read);
		CollectionAssert.AreEqual(input, output);

		Assert.ThrowsExactly<ServerOutputLimitException>(() =>
		{
			using var tooSmall = new FrameBoundedReadStream(new MemoryStream(input), maximum: input.Length - 1);

			_ = tooSmall.Read(new byte[input.Length], 0, input.Length);
		});
	}
}
