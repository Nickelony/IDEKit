using System.Text;
using StreamJsonRpc;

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
		byte[] input =
		[
			.. Frame("{\"a\":1}"),
			.. Frame("{\"b\":22}", "Content-Type: application/vscode-jsonrpc; charset=utf-8\r\n"),
			.. Frame(string.Empty),
		];

		using var bounded = new FrameBoundedReadStream(new MemoryStream(input), maxFrameBytes: 200);

		byte[] output = await ReadAllAsync(bounded, chunkLength, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreSequenceEqual(input, output);
	}

	[TestMethod]
	public async Task ReadAsync_AFrameOfExactlyTheMaximum_Passes()
	{
		byte[] input = Frame("{\"exact\":true}");

		using var bounded = new FrameBoundedReadStream(new MemoryStream(input), maxFrameBytes: input.Length);

		byte[] output = await ReadAllAsync(bounded, chunkLength: 5, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreSequenceEqual(input, output);
	}

	[TestMethod]
	public async Task ReadAsync_AFrameOneByteOverTheMaximum_ThrowsBeforeTheContentIsRead()
	{
		byte[] input = Frame("{\"over\":true}");
		int headerLength = "Content-Length: 13\r\n\r\n".Length;

		using var inner = new MemoryStream(input);
		using var bounded = new FrameBoundedReadStream(inner, maxFrameBytes: input.Length - 1);

		ServerOutputLimitException failure = await Assert
			.ThrowsExactlyAsync<ServerOutputLimitException>(async () =>
				await ReadAllAsync(bounded, chunkLength: 1, TestContext.CancellationToken).ConfigureAwait(false)
			)
			.ConfigureAwait(false);

		Assert.Contains(nameof(LanguageServerOutputOptions.MaxFrameBytes), failure.Message);
		Assert.Contains((input.Length - 1).ToString(System.Globalization.CultureInfo.InvariantCulture), failure.Message);
		Assert.AreEqual(headerLength, inner.Position, "The stream must stop at the end of the header block, before the content.");
	}

	[TestMethod]
	public async Task ReadAsync_AFrameThatAnnouncesMoreThanTheBound_ThrowsAfterTheOneReadThatCarriedTheHeader()
	{
		byte[] input = [.. Encoding.ASCII.GetBytes("Content-Length: 10000000\r\n\r\n"), .. new byte[100_000]];

		using var inner = new MemoryStream(input);
		using var bounded = new FrameBoundedReadStream(inner, maxFrameBytes: 1000);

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

		using var bounded = new FrameBoundedReadStream(new MemoryStream(input), maxFrameBytes: 100);

		await Assert
			.ThrowsExactlyAsync<ServerOutputLimitException>(async () =>
				await ReadAllAsync(bounded, chunkLength: 3, TestContext.CancellationToken).ConfigureAwait(false)
			)
			.ConfigureAwait(false);
	}

	// A line feed filler reads as a run of blank header lines, so a stream that miscounts the content of a frame stays silent instead of failing on its size.
	private static byte[] Raw(string headerLines, int contentBytes, char filler = 'x') =>
		[.. Encoding.Latin1.GetBytes($"{headerLines}\r\n\r\n"), .. Enumerable.Repeat((byte)filler, contentBytes)];

	private async Task<ServerOutputLimitException> ReadUntilItThrowsAsync(byte[] input, int maxFrameBytes, int chunkLength = 16)
	{
		using var bounded = new FrameBoundedReadStream(new MemoryStream(input), maxFrameBytes);

		return await Assert
			.ThrowsExactlyAsync<ServerOutputLimitException>(() => ReadAllAsync(bounded, chunkLength, TestContext.CancellationToken))
			.ConfigureAwait(false);
	}

	[TestMethod]
	[DataRow("Content-Length:30", 30)]
	[DataRow("Content-Length:   30", 30)]
	[DataRow("Content-Length: \t 30 \t ", 30)]
	[DataRow("content-length: 30", 30)]
	[DataRow("CONTENT-LENGTH: 30", 30)]
	[DataRow("Content-Length: 000000000000000000000000000000000030", 30)]
	[DataRow("Content-Length: 0", 0)]
	public async Task ReadAsync_AContentLengthTheBaseProtocolAllows_PassesEveryByteThroughUnchanged(string headerLine, int contentBytes)
	{
		byte[] input = [.. Raw(headerLine, contentBytes), .. Frame("{}")];

		using var bounded = new FrameBoundedReadStream(new MemoryStream(input), maxFrameBytes: 200);

		byte[] output = await ReadAllAsync(bounded, chunkLength: 3, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreSequenceEqual(input, output);
	}

	[TestMethod]
	[DataRow("Content-Length: 0000000001000000000")]
	[DataRow("Content-Length:00000000001000000000")]
	[DataRow("Content-Length: 0000000000000000000000000000000000000000001000")]
	[DataRow("Content-Length: \t 000000000000000000000999999999999999999 \t ")]
	public async Task ReadAsync_AZeroPaddedLengthPastTheBound_ThrowsBeforeTheContentIsRead(string headerLine)
	{
		ServerOutputLimitException failure = await ReadUntilItThrowsAsync(Raw(headerLine, contentBytes: 2000, filler: '\n'), maxFrameBytes: 100)
			.ConfigureAwait(false);

		Assert.Contains("announced a frame of", failure.Message);
		Assert.Contains(nameof(LanguageServerOutputOptions.MaxFrameBytes), failure.Message);
	}

	[TestMethod]
	[DataRow("Content-Length: +1000000000")]
	[DataRow("Content-Length: -5")]
	[DataRow("Content-Length: 12abc")]
	[DataRow("Content-Length: 1 2")]
	[DataRow("Content-Length: 0x10")]
	[DataRow("Content-Length: 1e9")]
	[DataRow("Content-Length:")]
	[DataRow("Content-Length:    ")]
	[DataRow("Content-Length: \f1000000000")]
	[DataRow("Content-Length: \v1000000000")]
	[DataRow("Content-Length: 1000000000 ")]
	public async Task ReadAsync_AContentLengthThatIsNotPlainDigits_ThrowsWithTheBoundNamed(string headerLine)
	{
		ServerOutputLimitException failure = await ReadUntilItThrowsAsync(Raw(headerLine, contentBytes: 10, filler: '\n'), maxFrameBytes: 100)
			.ConfigureAwait(false);

		Assert.Contains("not a plain run of digits", failure.Message);
		Assert.Contains(nameof(LanguageServerOutputOptions.MaxFrameBytes), failure.Message);
		Assert.Contains("100 bytes", failure.Message);
	}

	[TestMethod]
	[DataRow("Content-Length: 1000000000000000000")]
	[DataRow("Content-Length: 99999999999999999999")]
	[DataRow("Content-Length: 00000000000000000000000001000000000000000000")]
	public async Task ReadAsync_AContentLengthOfMoreThanEighteenDigitsAfterTheLeadingZeros_ThrowsWithTheBoundNamed(string headerLine)
	{
		ServerOutputLimitException failure = await ReadUntilItThrowsAsync(Raw(headerLine, contentBytes: 10, filler: '\n'), maxFrameBytes: 100)
			.ConfigureAwait(false);

		Assert.Contains("more than 18 digits", failure.Message);
		Assert.Contains(nameof(LanguageServerOutputOptions.MaxFrameBytes), failure.Message);
	}

	[TestMethod]
	public async Task ReadAsync_AContentLengthOfEighteenDigitsAfterTheLeadingZeros_IsComparedWithTheBound()
	{
		ServerOutputLimitException failure = await ReadUntilItThrowsAsync(
				Raw("Content-Length: 0000000000000000000999999999999999999", contentBytes: 10, filler: '\n'),
				maxFrameBytes: 100
			)
			.ConfigureAwait(false);

		Assert.Contains("announced a frame of", failure.Message);
		Assert.DoesNotContain("digits", failure.Message);
	}

	[TestMethod]
	[DataRow(47)]
	[DataRow(500)]
	public async Task ReadAsync_AContentLengthLineLongerThanTheTrackedWindow_ThrowsWithTheBoundNamed(int padding)
	{
		string headerLine = $"Content-Length:{new string(' ', padding)}30";

		ServerOutputLimitException failure = await ReadUntilItThrowsAsync(Raw(headerLine, contentBytes: 30, filler: '\n'), maxFrameBytes: 1000)
			.ConfigureAwait(false);

		Assert.Contains("longer than 64 bytes", failure.Message);
		Assert.Contains(nameof(LanguageServerOutputOptions.MaxFrameBytes), failure.Message);
	}

	[TestMethod]
	public async Task ReadAsync_AContentLengthLineAsLongAsTheTrackedWindow_Passes()
	{
		byte[] input = Raw($"Content-Length:{new string(' ', 46)}30", contentBytes: 30);

		using var bounded = new FrameBoundedReadStream(new MemoryStream(input), maxFrameBytes: 1000);

		byte[] output = await ReadAllAsync(bounded, chunkLength: 5, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreSequenceEqual(input, output);
	}

	[TestMethod]
	[DataRow("Content-Length: 5\r\nContent-Length: 5")]
	[DataRow("Content-Length: 5\r\ncontent-length: 5")]
	[DataRow("Content-Length: 5\r\nContent-Type: application/vscode-jsonrpc\r\nCONTENT-LENGTH: 50")]
	public async Task ReadAsync_ASecondContentLengthInOneHeaderBlock_ThrowsWithTheBoundNamed(string headerLines)
	{
		ServerOutputLimitException failure = await ReadUntilItThrowsAsync(Raw(headerLines, contentBytes: 5), maxFrameBytes: 1000).ConfigureAwait(false);

		Assert.Contains("repeats an earlier one", failure.Message);
		Assert.Contains(nameof(LanguageServerOutputOptions.MaxFrameBytes), failure.Message);
	}

	[TestMethod]
	public async Task ReadAsync_ARepeatedContentLengthOfAnotherCase_CannotHideTheNextFrameFromTheBound()
	{
		byte[] input =
		[
			.. Raw("Content-Length: 40\r\ncontent-length: 5", contentBytes: 40),
			.. Raw("Content-Length: 1000000000", contentBytes: 2000, filler: '\n'),
		];

		ServerOutputLimitException failure = await ReadUntilItThrowsAsync(input, maxFrameBytes: 200).ConfigureAwait(false);

		Assert.Contains("repeats an earlier one", failure.Message);
	}

	[TestMethod]
	[DataRow("Content-Length: 1000000000")]
	[DataRow("Content-Length: +1000000000")]
	[DataRow("Content-Length: 0000000001000000000")]
	[DataRow("Content-Length:00000000001000000000")]
	[DataRow("Content-Length: \f1000000000")]
	[DataRow("Content-Length: 1000000000 ")]
	[DataRow("Content-Length: 1000000000\r\nContent-Length: 5")]
	public async Task ReadAsync_ThroughTheMessageHandler_ALengthTheHandlerReadsAsHuge_NeverLetsTheContentThrough(string headerLines)
	{
		var host = new ClientCollaboratorTestHost(
			options: LanguageServerClientOptions.Default with
			{
				ServerOutput = LanguageServerOutputOptions.Default with { MaxFrameBytes = 1000 },
			}
		);

		using var inner = new MemoryStream(Raw(headerLines, contentBytes: 300_000, filler: '\n'));
		using HeaderDelimitedMessageHandler handler = host.SessionFactory.CreateMessageHandler(Stream.Null, inner, connectionGeneration: 1);

		await Assert
			.ThrowsExactlyAsync<ServerOutputLimitException>(async () => await handler.ReadAsync(TestContext.CancellationToken).ConfigureAwait(false))
			.ConfigureAwait(false);

		Assert.IsLessThanOrEqualTo(16 * 1024, (int)inner.Position, "The handler must not buffer the content of a frame past the bound.");
	}

	[TestMethod]
	public async Task ReadAsync_AHeaderBlockThatPassesTheBoundWithoutEnding_Throws()
	{
		using var bounded = new FrameBoundedReadStream(new MemoryStream(Encoding.ASCII.GetBytes(new string('h', 300))), maxFrameBytes: 100);

		ServerOutputLimitException failure = await Assert
			.ThrowsExactlyAsync<ServerOutputLimitException>(async () =>
				await ReadAllAsync(bounded, chunkLength: 16, TestContext.CancellationToken).ConfigureAwait(false)
			)
			.ConfigureAwait(false);

		Assert.Contains("header block", failure.Message);
		Assert.Contains(nameof(LanguageServerOutputOptions.MaxFrameBytes), failure.Message);
	}

	[TestMethod]
	public async Task ReadAsync_ContentThatLooksLikeAHeader_IsNotParsed()
	{
		byte[] input = [.. Frame("Content-Length: 99999\r\n\r\n"), .. Frame("{}")];

		using var bounded = new FrameBoundedReadStream(new MemoryStream(input), maxFrameBytes: 80);

		byte[] output = await ReadAllAsync(bounded, chunkLength: 11, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreSequenceEqual(input, output);
	}

	[TestMethod]
	public async Task ReadAsync_AFramePastTheBound_HandsTheFailureToTheCallbackBeforeThrowing()
	{
		ServerOutputLimitException? received = null;

		using var bounded = new FrameBoundedReadStream(
			new MemoryStream(Encoding.ASCII.GetBytes("Content-Length: 500\r\n\r\n")),
			maxFrameBytes: 100,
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

		using var bounded = new FrameBoundedReadStream(new MemoryStream(input), maxFrameBytes: input.Length);

		byte[] output = new byte[input.Length];
		int read = bounded.Read(output, 0, output.Length);

		Assert.AreEqual(input.Length, read);
		Assert.AreSequenceEqual(input, output);

		using var tooSmall = new FrameBoundedReadStream(new MemoryStream(input), maxFrameBytes: input.Length - 1);

		Assert.ThrowsExactly<ServerOutputLimitException>(() => _ = tooSmall.Read(new byte[input.Length], 0, input.Length));
	}
}
