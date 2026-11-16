namespace Nickelony.Lsp.Client.Tests;

/// <summary>
/// A write stream that forwards to another stream until a test blocks it, and then parks every write until the test
/// releases it.
/// </summary>
internal sealed class GatedForwardingWriteStream : Stream
{
	private readonly Stream _inner;

	private readonly TaskCompletionSource<bool> _writeStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private readonly TaskCompletionSource<bool> _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

	private volatile bool _isBlocked;

	/// <param name="inner">The stream that receives the writes while this stream is not blocked.</param>
	public GatedForwardingWriteStream(Stream inner) => _inner = inner;

	/// <summary>A task that completes when the first write reaches this stream while it is blocked.</summary>
	public Task WriteStarted => _writeStarted.Task;

	/// <summary>Parks every write that arrives from now on.</summary>
	public void Block() => _isBlocked = true;

	/// <summary>Lets the parked writes complete; they reach the inner stream.</summary>
	public void Release() => _release.TrySetResult(true);

	public override bool CanRead => false;
	public override bool CanSeek => false;
	public override bool CanWrite => true;
	public override long Length => throw new NotSupportedException();

	public override long Position
	{
		get => throw new NotSupportedException();
		set => throw new NotSupportedException();
	}

	public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

	public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

	public override void SetLength(long value) => throw new NotSupportedException();

	public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

	public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
	{
		await WaitWhileBlockedAsync(cancellationToken).ConfigureAwait(false);
		await _inner.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
	}

	public override async Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
	{
		await WaitWhileBlockedAsync(cancellationToken).ConfigureAwait(false);
		await _inner.WriteAsync(buffer.AsMemory(offset, count), cancellationToken).ConfigureAwait(false);
	}

	public override void Flush() { }

	public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	private async Task WaitWhileBlockedAsync(CancellationToken cancellationToken)
	{
		if (!_isBlocked)
			return;

		_writeStarted.TrySetResult(true);

		await _release.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
	}
}
