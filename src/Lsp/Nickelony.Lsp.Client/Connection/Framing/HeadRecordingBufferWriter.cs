using System.Buffers;

namespace Nickelony.Lsp.Client;

/// <summary>
/// An <see cref="IBufferWriter{T}"/> that passes every write to another writer and keeps
/// the first bytes of what it passed, so the hang report sees the head of an outgoing message without a second copy
/// of the whole message.
/// </summary>
internal sealed class HeadRecordingBufferWriter(IBufferWriter<byte> target, int maxHeadBytes) : IBufferWriter<byte>
{
	private readonly ArrayBufferWriter<byte> _head = new();

	// The buffer that the last request for memory returned, which the next advance reads the written bytes from.
	private Memory<byte> _lastRequested;

	/// <summary>The first bytes that were written, at most the bound that the writer was created with.</summary>
	internal ReadOnlySequence<byte> Head => new(_head.WrittenMemory);

	/// <summary>The number of bytes that were written.</summary>
	internal long TotalBytes { get; private set; }

	void IBufferWriter<byte>.Advance(int count)
	{
		int missing = maxHeadBytes - _head.WrittenCount;

		if (missing > 0 && count > 0)
			_head.Write(_lastRequested.Span[..Math.Min(count, missing)]);

		target.Advance(count);
		TotalBytes += count;
	}

	Memory<byte> IBufferWriter<byte>.GetMemory(int sizeHint) => _lastRequested = target.GetMemory(sizeHint);

	Span<byte> IBufferWriter<byte>.GetSpan(int sizeHint) => ((IBufferWriter<byte>)this).GetMemory(sizeHint).Span;
}
