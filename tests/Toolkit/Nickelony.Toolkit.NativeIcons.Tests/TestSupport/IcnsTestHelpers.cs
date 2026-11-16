using System.Buffers.Binary;
using System.Text;

namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>
/// Builds and parses ICNS files byte by byte, so the codec is checked against the layout and not against itself.
/// </summary>
internal static class IcnsTestHelpers
{
	/// <summary>Builds a file from entries of a four-letter type and their data.</summary>
	internal static byte[] Build(params (string Type, byte[] Data)[] entries)
	{
		int total = 8 + entries.Sum(entry => 8 + entry.Data.Length);
		byte[] file = new byte[total];

		Encoding.ASCII.GetBytes("icns").CopyTo(file, 0);
		BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(4), (uint)total);

		int offset = 8;

		foreach ((string type, byte[] data) in entries)
		{
			Encoding.ASCII.GetBytes(type).CopyTo(file, offset);
			BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(offset + 4), (uint)(8 + data.Length));
			data.CopyTo(file, offset + 8);
			offset += 8 + data.Length;
		}

		return file;
	}

	/// <summary>Lists the entries of a file in order, after checking that its lengths add up.</summary>
	internal static List<(string Type, byte[] Data)> Parse(byte[] file)
	{
		Assert.AreEqual("icns", Encoding.ASCII.GetString(file, 0, 4));
		Assert.AreEqual((uint)file.Length, BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(4)));

		List<(string Type, byte[] Data)> entries = [];

		for (int offset = 8; offset < file.Length; )
		{
			int length = (int)BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(offset + 4));
			entries.Add((Encoding.ASCII.GetString(file, offset, 4), file[(offset + 8)..(offset + length)]));
			offset += length;
		}

		return entries;
	}

	/// <summary>Run-length codes a plane the way the RGB and ARGB entries store one.</summary>
	internal static byte[] Rle(byte[] plane)
	{
		List<byte> coded = [];

		for (int i = 0; i < plane.Length; )
		{
			int run = 1;

			while (i + run < plane.Length && plane[i + run] == plane[i] && run < 130)
				run++;

			if (run >= 3)
			{
				coded.Add((byte)(run + 125));
				coded.Add(plane[i]);

				i += run;

				continue;
			}

			int literal = 0;

			while (i + literal < plane.Length && literal < 128 && !StartsRun(plane, i + literal))
				literal++;

			literal = Math.Max(literal, 1);

			coded.Add((byte)(literal - 1));
			coded.AddRange(plane.AsSpan(i, literal).ToArray());
			i += literal;
		}

		return [.. coded];
	}

	/// <summary>Makes a PNG of a square image whose pixels are a known function of the position.</summary>
	internal static RasterImage Pattern(int size, int seed)
	{
		byte[] pixels = new byte[size * size * 4];

		for (int y = 0; y < size; y++)
		{
			for (int x = 0; x < size; x++)
			{
				int at = ((y * size) + x) * 4;

				pixels[at] = (byte)((x * 7) + seed);
				pixels[at + 1] = (byte)((y * 5) + seed);
				pixels[at + 2] = (byte)(((x + y) * 3) + seed);
				pixels[at + 3] = (byte)(255 - ((x + y) % 4 * 20));
			}
		}

		return new RasterImage(size, size, pixels);
	}

	private static bool StartsRun(byte[] plane, int index) =>
		index + 2 < plane.Length && plane[index] == plane[index + 1] && plane[index] == plane[index + 2];
}
