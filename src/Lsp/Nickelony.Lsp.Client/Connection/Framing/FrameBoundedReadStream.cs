using System.Globalization;

namespace Nickelony.Lsp.Client;

/// <summary>
/// Passes the server's output through unchanged and throws a <see cref="ServerOutputLimitException"/> as soon as a frame
/// announces more bytes than <see cref="LanguageServerOutputOptions.MaxFrameBytes"/> allows.
/// </summary>
/// <remarks>
/// <para>
/// The stream compares the announced content length with the bound as the header block passes, before it lets the content through, so the message handler
/// never buffers more than the header block and the read that carried it. The header lines are <c>Content-Length: n</c>
/// and <c>Content-Type</c>, each ended by a line feed. A blank line ends the block, and a header block that passes the
/// bound without one fails the same way.
/// </para>
/// <para>
/// The stream also fails on a <c>Content-Length</c> it cannot compare with the bound, because the message handler reads
/// some forms differently, such as a sign, other whitespace, a name in one letter case only, and the last of several
/// lines, and could let a larger frame through. It accepts the plain form only: the name in any letter
/// case, then digits with optional spaces or tabs around them. The session fails on:
/// <list type="bullet">
/// <item><description>A sign, or a value that is not digits.</description></item>
/// <item><description>More than <see cref="MaxLengthDigits"/> digits after the leading zeros.</description></item>
/// <item><description>A line longer than <see cref="TrackedLineBytes"/> bytes.</description></item>
/// <item><description>A second line in one header block.</description></item>
/// </list>
/// </para>
/// <para>
/// The stream leaves its inner stream open, because the connection owns it.
/// </para>
/// </remarks>
internal sealed class FrameBoundedReadStream : Stream
{
	private const int TrackedLineBytes = 64;

	private const int MaxLengthDigits = 18;

	private static ReadOnlySpan<byte> ContentLengthName => "content-length:"u8;

	private readonly Stream _inner;
	private readonly long _maxFrameBytes;
	private readonly Action<ServerOutputLimitException>? _limitExceeded;
	private readonly byte[] _line = new byte[TrackedLineBytes];

	private int _lineLength;

	private bool _lineOverflowed;
	private bool _lengthAnnounced;

	private long _headerBytes;
	private long _announcedContentBytes;
	private long _remainingContentBytes;

	/// <param name="inner">The stream the server's output arrives on.</param>
	/// <param name="maxFrameBytes">The most bytes one frame may hold, header block and content together.</param>
	/// <param name="limitExceeded">
	/// Receives the failure immediately before the stream throws it, or <see langword="null"/> for none.
	/// </param>
	internal FrameBoundedReadStream(Stream inner, int maxFrameBytes, Action<ServerOutputLimitException>? limitExceeded = null)
	{
		_inner = inner;
		_maxFrameBytes = maxFrameBytes;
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

			if (_headerBytes > _maxFrameBytes)
			{
				throw Fail(
					string.Create(
						CultureInfo.InvariantCulture,
						$"The header block of a language server frame passed {_maxFrameBytes} bytes without ending, which is the {nameof(LanguageServerOutputOptions.MaxFrameBytes)} of {nameof(LanguageServerOutputOptions)}; the session ended. Raise the bound, or set it to null to remove it."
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

		if (StartsWithName(line))
			AnnounceLength(line[ContentLengthName.Length..]);

		_lineLength = 0;
		_lineOverflowed = false;

		if (!blockEnds)
			return;

		ValidateWithinBound(_headerBytes + _announcedContentBytes);

		_remainingContentBytes = _announcedContentBytes;
		_announcedContentBytes = 0;
		_lengthAnnounced = false;
		_headerBytes = 0;
	}

	private void AnnounceLength(ReadOnlySpan<byte> value)
	{
		if (_lineOverflowed)
			throw UnreadableLength($"on a line longer than {TrackedLineBytes} bytes, its carriage return included");

		if (_lengthAnnounced)
			throw UnreadableLength("that repeats an earlier one in its header block");

		_announcedContentBytes = ParseLength(value);
		_lengthAnnounced = true;

		ValidateWithinBound(_headerBytes + _announcedContentBytes);
	}

	private void ValidateWithinBound(long frameBytes)
	{
		if (frameBytes <= _maxFrameBytes)
			return;

		throw Fail(
			string.Create(
				CultureInfo.InvariantCulture,
				$"The language server announced a frame of {frameBytes} bytes, past the {nameof(LanguageServerOutputOptions.MaxFrameBytes)} of {_maxFrameBytes} bytes in {nameof(LanguageServerOutputOptions)}; the session ended. Raise the bound, or set it to null to remove it."
			)
		);
	}

	private ServerOutputLimitException UnreadableLength(string problem)
	{
		return Fail(
			string.Create(
				CultureInfo.InvariantCulture,
				$"The language server sent a Content-Length header {problem}, so the client cannot compare its frame with the {nameof(LanguageServerOutputOptions.MaxFrameBytes)} of {_maxFrameBytes} bytes in {nameof(LanguageServerOutputOptions)}; the session ended."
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

	private long ParseLength(ReadOnlySpan<byte> value)
	{
		value = TrimPadding(value);

		if (value.IsEmpty || value.ContainsAnyExceptInRange((byte)'0', (byte)'9'))
			throw UnreadableLength("that is not a plain run of digits");

		ReadOnlySpan<byte> significant = value.TrimStart((byte)'0');

		if (significant.Length > MaxLengthDigits)
			throw UnreadableLength($"with more than {MaxLengthDigits} digits after its leading zeros");

		long length = 0;

		foreach (byte digit in significant)
			length = (length * 10) + (digit - (byte)'0');

		return length;
	}

	private static ReadOnlySpan<byte> TrimPadding(ReadOnlySpan<byte> value)
	{
		while (!value.IsEmpty && value[0] is (byte)' ' or (byte)'\t')
			value = value[1..];

		while (!value.IsEmpty && value[^1] is (byte)' ' or (byte)'\t')
			value = value[..^1];

		return value;
	}
}
