namespace Nickelony.Toolkit.Imaging.Png.Tests;

/// <summary>
/// Checks each vector filter, the cost and the pack of the PNG writer against the byte-by-byte forms that the PNG
/// specification gives, over every length around the vector size, both pixel widths and the extreme byte values.
/// </summary>
[TestClass]
public sealed class PngRowFilterTests
{
	private static readonly string[] s_kinds = ["noise", "high", "alternating"];

	public static IEnumerable<object[]> Cases()
	{
		foreach (int length in Enumerable.Range(0, 70).Concat([128, 255, 1024]))
		{
			foreach (int bytesPerPixel in new[] { 3, 4 })
			{
				if (length % bytesPerPixel == 0)
					yield return new object[] { length, bytesPerPixel };
			}
		}
	}

	private static byte[] Row(int length, int seed, string kind)
	{
		byte[] bytes = new byte[length];

		switch (kind)
		{
			case "noise":
				new Random(seed).NextBytes(bytes);
				break;

			case "high":
				Array.Fill(bytes, (byte)255);
				break;

			default:
				for (int i = 0; i < length; i++)
					bytes[i] = (byte)(i % 2 == 0 ? 0 : 255);

				break;
		}

		return bytes;
	}

	private static byte[] Reference(int filter, byte[] current, byte[] previous, int bytesPerPixel)
	{
		byte[] result = new byte[current.Length];

		for (int i = 0; i < current.Length; i++)
		{
			int left = i >= bytesPerPixel ? current[i - bytesPerPixel] : 0;
			int up = previous[i];
			int upLeft = i >= bytesPerPixel ? previous[i - bytesPerPixel] : 0;

			int predicted = filter switch
			{
				1 => left,
				2 => up,
				3 => (left + up) / 2,
				4 => PngChunkOperations.Paeth(left, up, upLeft),
				_ => 0,
			};

			result[i] = (byte)(current[i] - predicted);
		}

		return result;
	}

	[TestMethod]
	[DynamicData(nameof(Cases))]
	public void Filters_AgreeWithTheReferenceForm(int length, int bytesPerPixel)
	{
		foreach (string kind in s_kinds)
		{
			byte[] current = Row(length, 1, kind);
			byte[] previous = Row(length, 2, kind == "alternating" ? "noise" : kind);

			byte[] sub = new byte[length];
			byte[] up = new byte[length];
			byte[] average = new byte[length];
			byte[] paeth = new byte[length];

			PngRowFilter.Sub(current, sub, bytesPerPixel);
			PngRowFilter.Up(current, previous, up);
			PngRowFilter.Average(current, previous, average, bytesPerPixel);
			PngRowFilter.Paeth(current, previous, paeth, bytesPerPixel);

			Assert.AreSequenceEqual(Reference(1, current, previous, bytesPerPixel), sub, $"Sub, {kind}, {length}");
			Assert.AreSequenceEqual(Reference(2, current, previous, bytesPerPixel), up, $"Up, {kind}, {length}");
			Assert.AreSequenceEqual(Reference(3, current, previous, bytesPerPixel), average, $"Average, {kind}, {length}");
			Assert.AreSequenceEqual(Reference(4, current, previous, bytesPerPixel), paeth, $"Paeth, {kind}, {length}");
		}
	}

	[TestMethod]
	[DataRow(0)]
	[DataRow(1)]
	[DataRow(15)]
	[DataRow(16)]
	[DataRow(17)]
	[DataRow(33)]
	[DataRow(255)]
	[DataRow(4096)]
	[DataRow(65536)]
	public void Cost_AgreesWithTheSumOfTheSignedMagnitudes(int length)
	{
		foreach (string kind in s_kinds)
		{
			byte[] row = Row(length, 9, kind);
			long expected = row.Sum(value => (long)Math.Abs((int)(sbyte)value));

			Assert.AreEqual(expected, PngRowFilter.Cost(row), $"{kind}, {length}");
		}
	}

	[TestMethod]
	public void Cost_AllBytesMinus128_CountsEachAs128()
	{
		byte[] row = new byte[100];

		Array.Fill(row, (byte)0x80);

		Assert.AreEqual(12800L, PngRowFilter.Cost(row));
	}

	[TestMethod]
	[DataRow(1)]
	[DataRow(2)]
	[DataRow(3)]
	[DataRow(4)]
	[DataRow(5)]
	[DataRow(7)]
	[DataRow(8)]
	[DataRow(13)]
	[DataRow(64)]
	public void Pack_EveryWidthAndOrder_AgreesWithAPixelByPixelCopy(int width)
	{
		byte[] source = new byte[width * 4];

		new Random(width).NextBytes(source);

		foreach (bool bgra in new[] { false, true })
		{
			byte[] rgb = new byte[width * 3];
			byte[] rgba = new byte[width * 4];

			PngWriter.Pack(source, rgb, 3, bgra);
			PngWriter.Pack(source, rgba, 4, bgra);

			int red = bgra ? 2 : 0;
			int blue = bgra ? 0 : 2;

			for (int x = 0; x < width; x++)
			{
				Assert.AreEqual(source[x * 4 + red], rgb[x * 3], $"{width}, {bgra}");
				Assert.AreEqual(source[x * 4 + 1], rgb[x * 3 + 1]);
				Assert.AreEqual(source[x * 4 + blue], rgb[x * 3 + 2]);

				Assert.AreEqual(source[x * 4 + red], rgba[x * 4]);
				Assert.AreEqual(source[x * 4 + blue], rgba[x * 4 + 2]);
				Assert.AreEqual(source[x * 4 + 3], rgba[x * 4 + 3]);
			}
		}
	}
}
