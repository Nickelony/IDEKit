using System.Buffers.Binary;

namespace Nickelony.Toolkit.NativeIcons;

/// <summary>Reads one pixel of an unfiltered PNG scanline as 8-bit red, green, blue and alpha.</summary>
internal sealed class PngPixelReader
{
	private readonly PngLayout _layout;

	private readonly byte[]? _palette;
	private readonly byte[]? _paletteAlpha;

	private readonly int[]? _transparentSamples;

	internal PngPixelReader(PngLayout layout, byte[]? palette, byte[]? transparency)
	{
		_layout = layout;
		_palette = palette;

		if (transparency is null)
			return;

		if (layout.ColorType == 3)
		{
			_paletteAlpha = transparency;
		}
		else if (layout.ColorType == 0 && transparency.Length >= 2)
		{
			_transparentSamples = [BinaryPrimitives.ReadUInt16BigEndian(transparency)];
		}
		else if (layout.ColorType == 2 && transparency.Length >= 6)
		{
			_transparentSamples =
			[
				.. Enumerable.Range(0, 3).Select(channel => (int)BinaryPrimitives.ReadUInt16BigEndian(transparency.AsSpan(channel * 2))),
			];
		}
	}

	/// <summary>Writes the four bytes of the pixel at a column of the scanline.</summary>
	/// <exception cref="InvalidDataException">A palette pixel names a color that the palette lacks.</exception>
	internal void Read(ReadOnlySpan<byte> line, int column, Span<byte> destination)
	{
		int channels = _layout.Channels;
		int first = column * channels;

		switch (_layout.ColorType)
		{
			case 0:
			{
				int gray = Sample(line, first);
				byte value = Scale(gray);

				Write(
					destination,
					red: value,
					green: value,
					blue: value,
					alpha: _transparentSamples is not null && _transparentSamples[0] == gray ? (byte)0 : (byte)255
				);

				break;
			}

			case 2:
			{
				int red = Sample(line, first);
				int green = Sample(line, first + 1);
				int blue = Sample(line, first + 2);

				bool transparent =
					_transparentSamples is not null
					&& _transparentSamples[0] == red
					&& _transparentSamples[1] == green
					&& _transparentSamples[2] == blue;

				Write(destination, red: Scale(red), green: Scale(green), blue: Scale(blue), alpha: transparent ? (byte)0 : (byte)255);
				break;
			}

			case 3:
			{
				int index = Sample(line, first);

				if (_palette is null || (index * 3) + 2 >= _palette.Length)
					throw new InvalidDataException("A pixel of the PNG file names a color that its palette lacks.");

				byte alpha = _paletteAlpha is not null && index < _paletteAlpha.Length ? _paletteAlpha[index] : (byte)255;

				Write(destination, red: _palette[index * 3], green: _palette[(index * 3) + 1], blue: _palette[(index * 3) + 2], alpha);
				break;
			}

			case 4:
			{
				byte value = Scale(Sample(line, first));
				Write(destination, red: value, green: value, blue: value, alpha: Scale(Sample(line, first + 1)));
				break;
			}

			default:
				Write(
					destination,
					red: Scale(Sample(line, first)),
					green: Scale(Sample(line, first + 1)),
					blue: Scale(Sample(line, first + 2)),
					alpha: Scale(Sample(line, first + 3))
				);

				break;
		}
	}

	private static void Write(Span<byte> destination, byte red, byte green, byte blue, byte alpha)
	{
		destination[0] = red;
		destination[1] = green;
		destination[2] = blue;
		destination[3] = alpha;
	}

	/// <summary>Reads the sample at an index of the scanline, counted in samples.</summary>
	private int Sample(ReadOnlySpan<byte> line, int index)
	{
		int depth = _layout.Depth;

		if (depth == 8)
			return line[index];

		if (depth == 16)
			return BinaryPrimitives.ReadUInt16BigEndian(line[(index * 2)..]);

		int bit = index * depth;

		return (line[bit >> 3] >> (8 - depth - (bit & 7))) & ((1 << depth) - 1);
	}

	/// <summary>Scales a sample of the image depth to eight bits.</summary>
	private byte Scale(int sample)
	{
		return _layout.Depth switch
		{
			8 => (byte)sample,
			16 => (byte)(((sample * 255) + 32767) / 65535),
			_ => (byte)(sample * 255 / ((1 << _layout.Depth) - 1)),
		};
	}
}
