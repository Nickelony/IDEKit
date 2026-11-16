using System.Text;
using System.Threading.Channels;

namespace Nickelony.Lsp.Client.Tests;

/// <summary>
/// The server end of a scripted connection: a read stream that yields the frames a test pushes and then blocks,
/// so the JSON-RPC read loop of the client stays alive while the test decides what the server says next.
/// </summary>
/// <remarks>
/// A read that the client cancels throws, as a read of a pipe does.
/// </remarks>
internal sealed class ScriptedServerFrameStream : Stream
{
	private readonly Channel<byte[]> _frames = Channel.CreateUnbounded<byte[]>();

	private byte[]? _currentFrame;
	private int _position;

	/// <summary>Queues one complete frame for the client to read.</summary>
	/// <param name="frame">The framed payload: the header and the body.</param>
	public void Push(string frame) => _frames.Writer.TryWrite(Encoding.UTF8.GetBytes(frame));

	public override bool CanRead => true;
	public override bool CanSeek => false;
	public override bool CanWrite => false;
	public override long Length => throw new NotSupportedException();

	public override long Position
	{
		get => throw new NotSupportedException();
		set => throw new NotSupportedException();
	}

	public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

	public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
	{
		while (_currentFrame is null || _position >= _currentFrame.Length)
		{
			if (!await _frames.Reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
				return 0;

			if (_frames.Reader.TryRead(out byte[]? frame))
			{
				_currentFrame = frame;
				_position = 0;
			}
		}

		int bytesToCopy = Math.Min(buffer.Length, _currentFrame.Length - _position);
		_currentFrame.AsMemory(_position, bytesToCopy).CopyTo(buffer);
		_position += bytesToCopy;

		return bytesToCopy;
	}

	public override void Flush() { }

	public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

	public override void SetLength(long value) => throw new NotSupportedException();

	public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
