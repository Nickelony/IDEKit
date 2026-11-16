using System.Buffers.Binary;

namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>
/// Sweeps hostile values through every field of the bitmap, ICO and ICNS headers,
/// and expects only an <see cref="InvalidDataException"/>.
/// </summary>
[TestClass]
public sealed class MalformedImageTests
{
	private static readonly uint[] s_hostileValues = [0u, 1u, 0xFFu, 0xFFFFu, 0x7FFFFFFFu, 0x80000000u, 0xFFFFFFFFu];

	[TestMethod]
	public void Decode_ABitmapWithAnyHeaderFieldSetToAnExtremeValue_ThrowsOnlyInvalidData()
	{
		byte[] palette8 = DibTestHelpers.Build(width: 5, height: 5, depth: 8, pixel: (_, _) => 0u, palette: [0x000000, 0xFFFFFF]);
		byte[] bitFields = DibTestHelpers.Build(width: 5, height: 5, depth: 16, pixel: (_, _) => 0u, masks: [0xF800, 0x07E0, 0x001F]);
		byte[] direct32 = DibTestHelpers.Build(width: 5, height: 5, depth: 32, pixel: (_, _) => 0xFF112233);

		foreach (byte[] bitmap in new[] { palette8, bitFields, direct32 })
			Sweep(bitmap, length: 64, data => new IconImage(width: 5, height: 5, bitsPerPixel: 0, data).Decode());
	}

	[TestMethod]
	public void Decode_AnIconFileWithAnyDirectoryFieldSetToAnExtremeValue_ThrowsOnlyInvalidData()
	{
		byte[] file = IconFileCodec.Encode(
			new IconImageSet([PeImageTestHelpers.Square(16, 1), IconImage.FromBitmap(IcnsTestHelpers.Pattern(16, 2))])
		);

		Sweep(file, length: 6 + 32, data => IconFileCodec.Decode(data).Select(image => image.BitsPerPixel).ToArray());
	}

	[TestMethod]
	public void Decode_AnIcnsFileWithAnyHeaderFieldSetToAnExtremeValue_ThrowsOnlyInvalidData()
	{
		byte[] file = IcnsCodec.Encode(
			new IconImageSet([IconImage.FromPng(IcnsTestHelpers.Pattern(16, 1)), IconImage.FromPng(IcnsTestHelpers.Pattern(32, 2))])
		);

		Sweep(file, length: 24, data => IcnsCodec.Decode(data));
	}

	private static void Sweep(byte[] original, int length, Func<byte[], object> decode)
	{
		List<string> failures = [];

		for (int offset = 0; offset + 4 <= length; offset++)
		{
			foreach (uint value in s_hostileValues)
			{
				byte[] mutated = (byte[])original.Clone();
				BinaryPrimitives.WriteUInt32LittleEndian(mutated.AsSpan(offset), value);

				try
				{
					_ = decode(mutated);
				}
				catch (InvalidDataException)
				{
					// The refusal the documentation promises.
				}
				catch (Exception exception)
				{
					failures.Add($"At {offset} = 0x{value:X}: {exception.GetType().Name}: {exception.Message}{exception.StackTrace?.Split('\n')[0]}");
				}
			}
		}

		Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
	}
}
