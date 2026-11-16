using System.Buffers.Binary;
using System.Text;

namespace Nickelony.Toolkit.SingleInstance;

/// <summary>
/// Writes and reads the command line a later instance hands to the owner: a marker, a count and each argument
/// as length-prefixed UTF-8.
/// </summary>
/// <remarks>
/// The reader refuses a count or a length past its bound before it allocates, so a peer that sends garbage costs
/// one refused message and no memory.
/// </remarks>
internal static class SingleInstanceMessageCodec
{
	internal const int MaxArgumentCount = 256;
	internal const int MaxArgumentBytes = 32 * 1024;

	private const int Marker = 0x3149534E;

	internal static async Task WriteAsync(Stream stream, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
	{
		var buffer = new MemoryStream();

		WriteInt(buffer, Marker);
		WriteInt(buffer, arguments.Count);

		foreach (string argument in arguments)
		{
			byte[] bytes = Encoding.UTF8.GetBytes(argument);

			WriteInt(buffer, bytes.Length);
			buffer.Write(bytes);
		}

		await stream.WriteAsync(buffer.ToArray(), cancellationToken).ConfigureAwait(false);
		await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <returns>The arguments, or <see langword="null"/> when the message breaks the marker or a bound.</returns>
	internal static async Task<string[]?> ReadAsync(Stream stream, CancellationToken cancellationToken)
	{
		if (await ReadIntAsync(stream, cancellationToken).ConfigureAwait(false) != Marker)
			return null;

		int count = await ReadIntAsync(stream, cancellationToken).ConfigureAwait(false);

		if (count is < 0 or > MaxArgumentCount)
			return null;

		string[] arguments = new string[count];

		for (int index = 0; index < count; index++)
		{
			int length = await ReadIntAsync(stream, cancellationToken).ConfigureAwait(false);

			if (length is < 0 or > MaxArgumentBytes)
				return null;

			byte[] bytes = new byte[length];
			await stream.ReadExactlyAsync(bytes, cancellationToken).ConfigureAwait(false);

			arguments[index] = Encoding.UTF8.GetString(bytes);
		}

		return arguments;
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
