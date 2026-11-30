using System.Buffers.Binary;

namespace Nickelony.Toolkit.Imaging.Psd;

/// <summary>
/// Reads one row of one channel of the image data section as 8-bit values. The data holds the channels one after the other, and
/// each channel holds its rows from the top, raw or packed with PackBits behind a table of the packed length of every row.
/// </summary>
internal ref struct PsdRowReader
{
	private readonly PsdLayout _layout;
	private readonly ReadOnlySpan<byte> _data;
	private readonly long[] _offsets;
	private readonly int[] _lengths;
	private readonly byte[] _row;

	/// <summary>Checks that the data holds every row the layout needs, before anything big is allocated.</summary>
	/// <exception cref="InvalidDataException">The data is shorter than the layout needs.</exception>
	internal PsdRowReader(PsdLayout layout, ReadOnlySpan<byte> data, bool packBits, int harmlessPixels, int maxRunBytesPerByte)
	{
		_layout = layout;
		_data = data;

		int rowBytes = layout.Width * layout.BytesPerSample;
		long rows = (long)layout.Channels * layout.Height;

		_row = new byte[rowBytes];
		_offsets = [];
		_lengths = [];

		if (!packBits)
		{
			if (rows * rowBytes > data.Length)
				throw new InvalidDataException("The image data of the PSD file is truncated.");

			return;
		}

		long entryBytes = layout.Large ? 4 : 2;

		if (rows * entryBytes > data.Length)
			throw new InvalidDataException("The row table of the PSD file is truncated.");

		if ((long)layout.Width * layout.Height > harmlessPixels && rows * rowBytes > (long)data.Length * maxRunBytesPerByte)
			throw new InvalidDataException("The PSD file holds less data than its size needs.");

		_offsets = new long[rows];
		_lengths = new int[rows];

		long offset = rows * entryBytes;

		for (int i = 0; i < rows; i++)
		{
			long length = layout.Large ? BinaryPrimitives.ReadUInt32BigEndian(data[(i * 4)..]) : BinaryPrimitives.ReadUInt16BigEndian(data[(i * 2)..]);

			if (length > data.Length - offset)
				throw new InvalidDataException("A packed row of the PSD file is longer than the data that is left.");

			_offsets[i] = offset;
			_lengths[i] = (int)length;
			offset += length;
		}
	}

	/// <summary>
	/// Reads the row of a channel into <paramref name="destination"/>, one value for each sample, from 0 to 1 at the precision that
	/// the file stores, so the caller converts to 8 bits once and after any arithmetic.
	/// </summary>
	/// <param name="channel">The channel, counted from the first.</param>
	/// <param name="y">The row, counted from the top.</param>
	/// <param name="destination">Receives one value for each pixel of the row.</param>
	/// <exception cref="InvalidDataException">A packed row ends before it holds the whole row.</exception>
	internal void ReadRow(int channel, int y, Span<float> destination)
	{
		int rowIndex = (channel * _layout.Height) + y;
		int rowBytes = _row.Length;

		ReadOnlySpan<byte> samples;

		if (_offsets.Length == 0)
		{
			samples = _data.Slice(rowIndex * rowBytes, rowBytes);
		}
		else
		{
			UnpackBits(_data.Slice((int)_offsets[rowIndex], _lengths[rowIndex]), _row);
			samples = _row;
		}

		switch (_layout.BytesPerSample)
		{
			case 1:
				for (int x = 0; x < destination.Length; x++)
					destination[x] = samples[x] / 255f;

				break;

			case 2:
				for (int x = 0; x < destination.Length; x++)
					destination[x] = BinaryPrimitives.ReadUInt16BigEndian(samples[(x * 2)..]) / 65535f;

				break;

			default:
				for (int x = 0; x < destination.Length; x++)
				{
					float value = BinaryPrimitives.ReadSingleBigEndian(samples[(x * 4)..]);

					destination[x] = float.IsNaN(value) ? 0f : Math.Clamp(value, 0f, 1f);
				}

				break;
		}
	}

	/// <summary>Unpacks a row of PackBits, where a count from 0 to 127 copies that many plus one bytes and a count from -127 to -1 repeats the next byte.</summary>
	private static void UnpackBits(ReadOnlySpan<byte> packed, Span<byte> row)
	{
		int source = 0;
		int target = 0;

		while (target < row.Length)
		{
			if (source >= packed.Length)
				throw new InvalidDataException("A packed row of the PSD file ends before it holds the whole row.");

			sbyte count = (sbyte)packed[source++];

			if (count >= 0)
			{
				int length = count + 1;

				if (packed.Length - source < length)
					throw new InvalidDataException("A packed row of the PSD file ends inside a literal run.");

				length = Math.Min(length, row.Length - target);
				packed.Slice(source, length).CopyTo(row[target..]);

				source += count + 1;
				target += length;
			}
			else if (count != -128)
			{
				if (source >= packed.Length)
					throw new InvalidDataException("A packed row of the PSD file ends inside a repeated run.");

				int length = Math.Min(1 - count, row.Length - target);

				row.Slice(target, length).Fill(packed[source++]);
				target += length;
			}
		}
	}
}
