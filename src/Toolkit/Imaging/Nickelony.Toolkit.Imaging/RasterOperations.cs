namespace Nickelony.Toolkit.Imaging;

/// <summary>Scales the pixels of a <see cref="RasterImage"/> in linear light on premultiplied alpha.</summary>
internal static class RasterOperations
{
	private static readonly float[] s_linearOfSrgb = BuildLinearTable();

	/// <summary>Builds the pixels of the image at another size.</summary>
	internal static byte[] Resize(RasterImage source, int width, int height)
	{
		ReadOnlySpan<byte> pixels = source.Pixels.Span;

		(int First, float[] Weights)[] columns = BuildTaps(source.Width, width);
		(int First, float[] Weights)[] rows = BuildTaps(source.Height, height);

		byte[] output = new byte[width * height * 4];

		// A row of the source is scaled across once. Only a row that a later target row also needs stays cached, so a shrink
		// to a strip holds a few rows and not every source row.
		float[]?[] scaledRows = new float[]?[source.Height];
		float[] accumulator = new float[width * 4];
		float[] transient = new float[width * 4];

		for (int y = 0; y < height; y++)
		{
			(int First, float[] Weights) rowTaps = rows[y];

			Array.Clear(accumulator);

			for (int k = 0; k < rowTaps.Weights.Length; k++)
			{
				int sourceRow = rowTaps.First + k;
				bool neededLater = y + 1 < height && sourceRow >= rows[y + 1].First;

				float[]? cached = scaledRows[sourceRow];
				float[] scaled = cached ?? (neededLater ? new float[width * 4] : transient);

				if (cached is null)
				{
					ScaleRow(pixels.Slice(sourceRow * source.Width * 4, source.Width * 4), columns, scaled);

					if (neededLater)
						scaledRows[sourceRow] = scaled;
				}

				float weight = rowTaps.Weights[k];

				for (int i = 0; i < accumulator.Length; i++)
					accumulator[i] += weight * scaled[i];
			}

			WriteRow(accumulator, output.AsSpan(y * width * 4, width * 4));

			if (y + 1 < height)
			{
				for (int j = rowTaps.First; j < rows[y + 1].First; j++)
					scaledRows[j] = null;
			}
		}

		return output;
	}

	private static void ScaleRow(ReadOnlySpan<byte> row, (int First, float[] Weights)[] columns, float[] scaled)
	{
		for (int x = 0; x < columns.Length; x++)
		{
			(int First, float[] Weights) taps = columns[x];

			float red = 0;
			float green = 0;
			float blue = 0;
			float alpha = 0;

			for (int k = 0; k < taps.Weights.Length; k++)
			{
				int offset = (taps.First + k) * 4;
				float covered = taps.Weights[k] * (row[offset + 3] * (1f / 255f));

				red += s_linearOfSrgb[row[offset]] * covered;
				green += s_linearOfSrgb[row[offset + 1]] * covered;
				blue += s_linearOfSrgb[row[offset + 2]] * covered;
				alpha += covered;
			}

			scaled[x * 4] = red;
			scaled[(x * 4) + 1] = green;
			scaled[(x * 4) + 2] = blue;
			scaled[(x * 4) + 3] = alpha;
		}
	}

	private static void WriteRow(float[] accumulator, Span<byte> destination)
	{
		for (int x = 0; x < destination.Length; x += 4)
		{
			float alpha = Math.Clamp(accumulator[x + 3], 0f, 1f);
			int alphaByte = (int)((alpha * 255f) + 0.5f);

			if (alphaByte == 0)
			{
				destination[x] = 0;
				destination[x + 1] = 0;
				destination[x + 2] = 0;
				destination[x + 3] = 0;

				continue;
			}

			destination[x] = SrgbOfLinear(accumulator[x] / alpha);
			destination[x + 1] = SrgbOfLinear(accumulator[x + 1] / alpha);
			destination[x + 2] = SrgbOfLinear(accumulator[x + 2] / alpha);
			destination[x + 3] = (byte)alphaByte;
		}
	}

	/// <summary>
	/// Lists, for each target position, the first source position it reads and the weight of each source position
	/// from there.
	/// </summary>
	private static (int First, float[] Weights)[] BuildTaps(int sourceLength, int targetLength)
	{
		var taps = new (int First, float[] Weights)[targetLength];
		double scale = (double)sourceLength / targetLength;

		for (int i = 0; i < targetLength; i++)
		{
			if (sourceLength == targetLength)
				taps[i] = (i, [1f]);
			else if (sourceLength > targetLength)
				taps[i] = AreaTaps(i * scale, scale, sourceLength);
			else
				taps[i] = LinearTaps(((i + 0.5) * scale) - 0.5, sourceLength);
		}

		return taps;
	}

	/// <summary>
	/// Weights the source pixels that the span from <paramref name="start"/> covers by the length they share with it.
	/// </summary>
	private static (int First, float[] Weights) AreaTaps(double start, double length, int sourceLength)
	{
		double end = start + length;

		int first = (int)Math.Floor(start);
		int last = Math.Min((int)Math.Ceiling(end) - 1, sourceLength - 1);

		double[] overlaps = new double[last - first + 1];
		double total = 0;

		for (int j = first; j <= last; j++)
		{
			double overlap = Math.Max(0, Math.Min(end, j + 1) - Math.Max(start, j));

			overlaps[j - first] = overlap;
			total += overlap;
		}

		float[] weights = new float[overlaps.Length];

		for (int j = 0; j < weights.Length; j++)
			weights[j] = (float)(overlaps[j] / total);

		return (first, weights);
	}

	/// <summary>Weights the two source pixels around a position, which lies between the pixel centers.</summary>
	private static (int First, float[] Weights) LinearTaps(double position, int sourceLength)
	{
		int first = (int)Math.Floor(position);
		double fraction = position - first;

		int low = Math.Clamp(first, 0, sourceLength - 1);
		int high = Math.Clamp(first + 1, 0, sourceLength - 1);

		return low == high ? (low, [1f]) : (low, [(float)(1 - fraction), (float)fraction]);
	}

	private static byte SrgbOfLinear(float linear)
	{
		float value = Math.Clamp(linear, 0f, 1f);
		float encoded = value <= 0.0031308f ? 12.92f * value : (1.055f * MathF.Pow(value, 1f / 2.4f)) - 0.055f;

		return (byte)((encoded * 255f) + 0.5f);
	}

	private static float[] BuildLinearTable()
	{
		float[] table = new float[256];

		for (int i = 0; i < table.Length; i++)
		{
			double value = i / 255.0;
			table[i] = (float)(value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4));
		}

		return table;
	}
}
