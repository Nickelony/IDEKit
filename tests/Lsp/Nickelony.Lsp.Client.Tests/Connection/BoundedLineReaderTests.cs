namespace Nickelony.Lsp.Client.Tests;

[TestClass]
public sealed class BoundedLineReaderTests
{
	public TestContext TestContext { get; set; } = null!;

	private async Task<List<string>> ReadAllLinesAsync(string text, int chunkLength, int? maximum)
	{
		var reader = new BoundedLineReader(new ChunkedTextReader(text, chunkLength), maximum);
		var lines = new List<string>();

		while (await reader.ReadLineAsync(TestContext.CancellationToken).ConfigureAwait(false) is { } line)
			lines.Add(line);

		return lines;
	}

	[TestMethod]
	[DataRow(1)]
	[DataRow(2)]
	[DataRow(3)]
	[DataRow(4096)]
	public async Task ReadLineAsync_SplitsOnLineFeedCarriageReturnAndBoth_WhereverTheChunksEnd(int chunkLength)
	{
		List<string> lines = await ReadAllLinesAsync("one\ntwo\r\nthree\rfour\r\n\r\nfive", chunkLength, maximum: null).ConfigureAwait(false);

		CollectionAssert.AreEqual(new[] { "one", "two", "three", "four", string.Empty, "five" }, lines);
	}

	[TestMethod]
	public async Task ReadLineAsync_AtTheEndOfAStreamThatEndsWithATerminator_ReturnsNoEmptyLine()
	{
		List<string> lines = await ReadAllLinesAsync("only\n", chunkLength: 4096, maximum: null).ConfigureAwait(false);

		CollectionAssert.AreEqual(new[] { "only" }, lines);
	}

	[TestMethod]
	public async Task ReadLineAsync_ALineOfExactlyTheMaximum_IsReturned()
	{
		List<string> lines = await ReadAllLinesAsync("12345\n12345", chunkLength: 2, maximum: 5).ConfigureAwait(false);

		CollectionAssert.AreEqual(new[] { "12345", "12345" }, lines);
	}

	[TestMethod]
	[DataRow(1)]
	[DataRow(4096)]
	public async Task ReadLineAsync_ALineOneCharacterOverTheMaximum_ThrowsBeforeItsTerminator(int chunkLength)
	{
		ServerOutputLimitException failure = await Assert
			.ThrowsExactlyAsync<ServerOutputLimitException>(async () =>
				await ReadAllLinesAsync("12345\n123456", chunkLength, maximum: 5).ConfigureAwait(false)
			)
			.ConfigureAwait(false);

		Assert.Contains(nameof(ServerOutputOptions.StandardErrorLineCharactersMaximum), failure.Message);
		Assert.Contains("5 characters", failure.Message);
	}

	[TestMethod]
	public async Task ReadLineAsync_WithNoMaximum_ReadsALineOfAnyLength()
	{
		string longLine = new('z', 200_000);

		List<string> lines = await ReadAllLinesAsync(longLine + "\nnext", chunkLength: 4096, maximum: null).ConfigureAwait(false);

		CollectionAssert.AreEqual(new[] { longLine, "next" }, lines);
	}

	private sealed class ChunkedTextReader(string text, int chunkLength) : TextReader
	{
		private int _position;

		public override ValueTask<int> ReadAsync(Memory<char> buffer, CancellationToken cancellationToken = default)
		{
			int count = Math.Min(Math.Min(chunkLength, buffer.Length), text.Length - _position);

			text.AsMemory(_position, count).CopyTo(buffer);
			_position += count;
			return ValueTask.FromResult(count);
		}
	}
}
