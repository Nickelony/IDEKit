using System.Globalization;

namespace Nickelony.Lsp.Client;

/// <summary>
/// Passes the server's output through unchanged and throws a <see cref="ServerOutputLimitException"/> as soon as a frame announces more bytes
/// than <see cref="ServerOutputOptions.FrameBytesMaximum"/> allows.
/// </summary>
/// <remarks>
/// <para>
/// The stream reads the header block of each frame as the bytes pass and compares the announced content length with the bound before it lets the
/// content through, so the message handler never buffers more than the header block and the read that carried it. The header lines are
/// the <c>Content-Length: n</c> and <c>Content-Type</c> lines of the base protocol, each ended by a line feed, and a blank line ends the block.
/// A header block that passes the bound without a blank line fails the same way.
/// </para>
/// <para>
/// The stream leaves its inner stream open, because the connection owns it.
/// </para>
/// </remarks>
internal sealed class FrameBoundedReadStream : Stream
{
	private const int TrackedLineBytes = 64;

	private static ReadOnlySpan<byte> ContentLengthName => "content-length:"u8;

	private readonly Stream _inner;
	private readonly long _maximum;
	private readonly Action<ServerOutputLimitException>? _limitExceeded;
	private readonly byte[] _line = new byte[TrackedLineBytes];

	private int _lineLength;
	private bool _lineOverflowed;
	private long _headerBytes;
	private long _announcedContentBytes;
	private long _remainingContentBytes;

	/// <param name="inner">The stream the server's output arrives on.</param>
	/// <param name="maximum">The most bytes one frame may hold, header block and content together.</param>
	/// <param name="limitExceeded">Receives the failure immediately before the stream throws it, or <see langword="null"/> for none.</param>
	internal FrameBoundedReadStream(Stream inner, int maximum, Action<ServerOutputLimitException>? limitExceeded = null)
	{
		_inner = inner;
		_maximum = maximum;
		_limitExceeded = limitExceeded;
	}

	/// <inheritdoc/>
	public override bool CanRead => true;

	/// <inheritdoc/>
	public override bool CanSeek => false;

	/// <inheritdoc/>
	public override bool CanWrite => false;

	/// <inheritdoc/>
	public override long Length => throw new NotSupportedException();

	/// <inheritdoc/>
	public override long Position
	{
		get => throw new NotSupportedException();
		set => throw new NotSupportedException();
	}

	/// <inheritdoc/>
	public override int Read(Span<byte> buffer)
	{
		int read = _inner.Read(buffer);

		Scan(buffer[..read]);
		return read;
	}

	/// <inheritdoc/>
	public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

	/// <inheritdoc/>
	public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
	{
		int read = await _inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);

		Scan(buffer.Span[..read]);
		return read;
	}

	/// <inheritdoc/>
	public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
		ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

	/// <inheritdoc/>
	public override void Flush() { }

	/// <inheritdoc/>
	public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

	/// <inheritdoc/>
	public override void SetLength(long value) => throw new NotSupportedException();

	/// <inheritdoc/>
	public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

	private void Scan(ReadOnlySpan<byte> bytes)
	{
		while (!bytes.IsEmpty)
		{
			if (_remainingContentBytes > 0)
			{
				int content = (int)Math.Min(_remainingContentBytes, bytes.Length);

				_remainingContentBytes -= content;
				bytes = bytes[content..];
				continue;
			}

			byte value = bytes[0];

			bytes = bytes[1..];
			_headerBytes++;

			if (_headerBytes > _maximum)
			{
				throw Fail(
					string.Create(
						CultureInfo.InvariantCulture,
						$"The header block of a language server frame passed {_maximum} bytes without ending, which is the {nameof(ServerOutputOptions.FrameBytesMaximum)} of {nameof(ServerOutputOptions)}; the session ended. Raise the bound, or set it to null to remove it."
					)
				);
			}

			if (value != (byte)'\n')
			{
				TrackLineByte(value);
				continue;
			}

			EndLine();
		}
	}

	private void TrackLineByte(byte value)
	{
		if (_lineLength < TrackedLineBytes)
			_line[_lineLength++] = value;
		else
			_lineOverflowed = true;
	}

	private void EndLine()
	{
		ReadOnlySpan<byte> line = _line.AsSpan(0, _lineLength);

		if (!line.IsEmpty && line[^1] == (byte)'\r')
			line = line[..^1];

		bool blockEnds = line.IsEmpty && !_lineOverflowed;
		bool announcesLength = !_lineOverflowed && StartsWithName(line);

		if (announcesLength)
		{
			_announcedContentBytes = ParseLength(line[ContentLengthName.Length..]);
			EnsureWithinBound(_headerBytes + _announcedContentBytes);
		}

		_lineLength = 0;
		_lineOverflowed = false;

		if (!blockEnds)
			return;

		EnsureWithinBound(_headerBytes + _announcedContentBytes);

		_remainingContentBytes = _announcedContentBytes;
		_announcedContentBytes = 0;
		_headerBytes = 0;
	}

	private void EnsureWithinBound(long frameBytes)
	{
		if (frameBytes <= _maximum)
			return;

		throw Fail(
			string.Create(
				CultureInfo.InvariantCulture,
				$"The language server announced a frame of {frameBytes} bytes, past the {nameof(ServerOutputOptions.FrameBytesMaximum)} of {_maximum} bytes in {nameof(ServerOutputOptions)}; the session ended. Raise the bound, or set it to null to remove it."
			)
		);
	}

	private ServerOutputLimitException Fail(string message)
	{
		var failure = new ServerOutputLimitException(message);

		_limitExceeded?.Invoke(failure);
		return failure;
	}

	private static bool StartsWithName(ReadOnlySpan<byte> line)
	{
		if (line.Length < ContentLengthName.Length)
			return false;

		for (int i = 0; i < ContentLengthName.Length; i++)
		{
			byte value = line[i];

			if ((value is >= (byte)'A' and <= (byte)'Z' ? value + 32 : value) != ContentLengthName[i])
				return false;
		}

		return true;
	}

	// A value that is no run of digits is no announcement: the message handler rejects the header itself, so the stream reports a size of zero.
	private static long ParseLength(ReadOnlySpan<byte> value)
	{
		long length = 0;
		int digits = 0;

		foreach (byte character in value)
		{
			if (character is (byte)' ' or (byte)'\t')
			{
				if (digits == 0)
					continue;

				break;
			}

			if (character is < (byte)'0' or > (byte)'9' || ++digits > 18)
				return 0;

			length = (length * 10) + (character - (byte)'0');
		}

		return length;
	}
}
