using System.Buffers.Binary;
using System.Text;

namespace Nickelony.Toolkit.SingleInstance;

/// <summary>
/// Writes and reads a close request and its answer: a marker and a text for the request, a status byte and a text
/// for the answer.
/// </summary>
/// <remarks>
/// The reader refuses a length past its bound before it allocates, so a peer that sends garbage costs one refused
/// message and no memory.
/// </remarks>
internal static class CloseRequestCodec
{
	internal const int MaxTextBytes = 4096;

	internal const byte AgreedStatus = 1;
	internal const byte RefusedStatus = 2;

	private const int Marker = 0x3143534E;

	internal static async Task WriteRequestAsync(Stream stream, string? reason, CancellationToken cancellationToken)
	{
		var buffer = new MemoryStream();

		WriteInt(buffer, Marker);
		WriteText(buffer, reason);

		await stream.WriteAsync(buffer.ToArray(), cancellationToken).ConfigureAwait(false);
		await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <returns>
	/// The reason text of the request, which is empty when none was sent; <see langword="null"/> when the message
	/// breaks the marker or a bound.
	/// </returns>
	internal static async Task<string?> ReadRequestAsync(Stream stream, CancellationToken cancellationToken)
	{
		if (await ReadIntAsync(stream, cancellationToken).ConfigureAwait(false) != Marker)
			return null;

		return await ReadTextAsync(stream, cancellationToken).ConfigureAwait(false);
	}

	internal static async Task WriteAnswerAsync(Stream stream, byte status, string? reason, CancellationToken cancellationToken)
	{
		var buffer = new MemoryStream();

		buffer.WriteByte(status);
		WriteText(buffer, reason);

		await stream.WriteAsync(buffer.ToArray(), cancellationToken).ConfigureAwait(false);
		await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <returns>The status and the reason text, or <see langword="null"/> when the answer breaks a bound.</returns>
	internal static async Task<(byte Status, string Reason)?> ReadAnswerAsync(Stream stream, CancellationToken cancellationToken)
	{
		byte[] status = new byte[1];
		await stream.ReadExactlyAsync(status, cancellationToken).ConfigureAwait(false);

		string? reason = await ReadTextAsync(stream, cancellationToken).ConfigureAwait(false);

		return reason is null ? null : (status[0], reason);
	}

	private static void WriteText(Stream stream, string? text)
	{
		byte[] bytes = Encoding.UTF8.GetBytes(text ?? string.Empty);

		if (bytes.Length > MaxTextBytes)
			bytes = bytes[..MaxTextBytes];

		WriteInt(stream, bytes.Length);
		stream.Write(bytes);
	}

	private static async Task<string?> ReadTextAsync(Stream stream, CancellationToken cancellationToken)
	{
		int length = await ReadIntAsync(stream, cancellationToken).ConfigureAwait(false);

		if (length is < 0 or > MaxTextBytes)
			return null;

		byte[] bytes = new byte[length];
		await stream.ReadExactlyAsync(bytes, cancellationToken).ConfigureAwait(false);

		return Encoding.UTF8.GetString(bytes);
	}

	private static void WriteInt(Stream stream, int value)
	{
		Span<byte> bytes = stackalloc byte[sizeof(int)];
		BinaryPrimitives.WriteInt32LittleEndian(bytes, value);

		stream.Write(bytes);
	}

	private static async Task<int> ReadIntAsync(Stream stream, CancellationToken cancellationToken)
	{
		byte[] bytes = new byte[sizeof(int)];
		await stream.ReadExactlyAsync(bytes, cancellationToken).ConfigureAwait(false);

		return BinaryPrimitives.ReadInt32LittleEndian(bytes);
	}
}
