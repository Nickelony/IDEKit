using System.Buffers.Binary;
using System.Text;

namespace Nickelony.Toolkit.Imaging.Psd.Tests;

/// <summary>
/// Builds PSD and PSB files byte by byte, the way the specification lays them out, with their own PackBits packer, so the
/// decoder meets every color mode, depth and flattened-copy case without a file from a program.
/// </summary>
internal static class PsdTestHelpers
{
	/// <summary>One image resource block: the signature, the id, a padded Pascal name and the data, padded to an even length.</summary>
	internal static byte[] Resource(int id, string name, byte[] data)
	{
		List<byte> block = [.. "8BIM"u8.ToArray()];

		block.AddRange([(byte)(id >> 8), (byte)id]);
		block.Add((byte)name.Length);
		block.AddRange(Encoding.ASCII.GetBytes(name));

		if ((1 + name.Length) % 2 == 1)
			block.Add(0);

		block.AddRange(BigEndian((uint)data.Length));
		block.AddRange(data);

		if (data.Length % 2 == 1)
			block.Add(0);

		return [.. block];
	}

	/// <summary>The version info resource, whose second field says whether the flattened copy is real.</summary>
	internal static byte[] VersionInfo(bool hasRealMergedData)
	{
		List<byte> data = [.. BigEndian(1), (byte)(hasRealMergedData ? 1 : 0)];

		foreach (string name in new[] { "Adobe Photoshop", "Adobe Photoshop" })
		{
			data.AddRange(BigEndian((uint)name.Length));
			data.AddRange(Encoding.BigEndianUnicode.GetBytes(name));
		}

		data.AddRange(BigEndian(1));

		return Resource(1057, string.Empty, [.. data]);
	}

	/// <summary>
	/// Builds a file. The function gives the sample of a channel at a column and row: a whole number for 8 and 16 bits and a
	/// fraction of 1 for 32 bits.
	/// </summary>
	internal static byte[] Build(
		int width,
		int height,
		int channels,
		int depth,
		int mode,
		Func<int, int, int, double> sample,
		int compression = 0,
		bool large = false,
		byte[]? resources = null,
		byte[]? colorModeData = null,
		byte[]? layerSection = null
	)
	{
		List<byte> file = [.. "8BPS"u8.ToArray(), 0, (byte)(large ? 2 : 1), .. new byte[6]];

		file.AddRange([(byte)(channels >> 8), (byte)channels]);
		file.AddRange(BigEndian((uint)height));
		file.AddRange(BigEndian((uint)width));
		file.AddRange([(byte)(depth >> 8), (byte)depth, (byte)(mode >> 8), (byte)mode]);

		file.AddRange(BigEndian((uint)(colorModeData?.Length ?? 0)));
		file.AddRange(colorModeData ?? []);

		file.AddRange(BigEndian((uint)(resources?.Length ?? 0)));
		file.AddRange(resources ?? []);

		byte[] layers = layerSection ?? [];

		if (large)
			file.AddRange(BigEndian64((ulong)layers.Length));
		else
			file.AddRange(BigEndian((uint)layers.Length));

		file.AddRange(layers);
		file.AddRange([(byte)(compression >> 8), (byte)compression]);

		List<byte[]> rows = [];

		for (int channel = 0; channel < channels; channel++)
		{
			for (int y = 0; y < height; y++)
				rows.Add(Row(width, depth, x => sample(channel, x, y)));
		}

		if (compression == 0)
		{
			foreach (byte[] row in rows)
				file.AddRange(row);

			return [.. file];
		}

		List<byte[]> packed = [.. rows.Select(PackBits)];

		foreach (byte[] row in packed)
			file.AddRange(large ? BigEndian((uint)row.Length) : [(byte)(row.Length >> 8), (byte)row.Length]);

		foreach (byte[] row in packed)
			file.AddRange(row);

		return [.. file];
	}

	/// <summary>
	/// The content of a layer and mask section that states a layer count. At 8 bits the count opens the layer info, and at 16 and 32 bits
	/// the layer info is empty and the count opens the tagged block that holds the layers. A negative count marks that the first extra
	/// channel holds the transparency of the merged image.
	/// </summary>
	internal static byte[] LayerSection(int count, int depth, bool large)
	{
		byte[] countBytes = [(byte)(count >> 8), (byte)count];
		List<byte> section = [];

		if (depth == 8)
		{
			section.AddRange(large ? BigEndian64(2) : BigEndian(2));
			section.AddRange(countBytes);
			section.AddRange(BigEndian(0));

			return [.. section];
		}

		section.AddRange(large ? BigEndian64(0) : BigEndian(0));
		section.AddRange(BigEndian(0));
		section.AddRange("8BIM"u8.ToArray());
		section.AddRange(depth == 16 ? "Lr16"u8.ToArray() : "Lr32"u8.ToArray());
		section.AddRange(large ? BigEndian64(2) : BigEndian(2));
		section.AddRange(countBytes);

		return [.. section];
	}

	/// <summary>One image resource block with the given signature, which <see cref="Resource"/> writes as 8BIM.</summary>
	internal static byte[] ResourceWithSignature(string signature, int id, byte[] data)
	{
		byte[] block = Resource(id, string.Empty, data);

		Encoding.ASCII.GetBytes(signature).CopyTo(block, 0);

		return block;
	}

	/// <summary>The offset of the compression field of the image data section of a file with no resources, color mode data or layers.</summary>
	internal static int ImageDataOffset(bool large) => 26 + 4 + 4 + (large ? 8 : 4);

	private static byte[] Row(int width, int depth, Func<int, double> sample)
	{
		List<byte> row = [];

		for (int x = 0; x < width; x++)
		{
			double value = sample(x);

			switch (depth)
			{
				case 8:
					row.Add((byte)value);
					break;

				case 16:
					row.AddRange([(byte)((int)value >> 8), (byte)(int)value]);
					break;

				default:
					row.AddRange(BigEndian((uint)BitConverter.SingleToInt32Bits((float)value)));
					break;
			}
		}

		return [.. row];
	}

	/// <summary>Packs a row: a run of three or more equal bytes as a repeat, and everything else as literal runs of at most 128.</summary>
	private static byte[] PackBits(byte[] row)
	{
		List<byte> output = [];
		int index = 0;

		while (index < row.Length)
		{
			int run = 1;

			while (index + run < row.Length && run < 128 && row[index + run] == row[index])
				run++;

			if (run >= 3)
			{
				output.Add((byte)(1 - run));
				output.Add(row[index]);

				index += run;
				continue;
			}

			int literal = 1;

			while (index + literal < row.Length && literal < 128 && !(index + literal + 2 < row.Length && row[index + literal] == row[index + literal + 1] && row[index + literal] == row[index + literal + 2]))
				literal++;

			output.Add((byte)(literal - 1));
			output.AddRange(row[index..(index + literal)]);

			index += literal;
		}

		return [.. output];
	}

	private static byte[] BigEndian(uint value)
	{
		byte[] bytes = new byte[4];
		BinaryPrimitives.WriteUInt32BigEndian(bytes, value);

		return bytes;
	}

	private static byte[] BigEndian64(ulong value)
	{
		byte[] bytes = new byte[8];
		BinaryPrimitives.WriteUInt64BigEndian(bytes, value);

		return bytes;
	}
}
