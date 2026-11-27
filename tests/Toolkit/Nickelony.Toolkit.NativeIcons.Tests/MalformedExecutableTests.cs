using System.Buffers.Binary;

namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>
/// Sweeps hostile values through every field of the headers and the resource section,
/// and expects only the documented refusals.
/// </summary>
[TestClass]
public sealed class MalformedExecutableTests
{
	private const int HeadersEnd = 0x400;
	private const int ResourceStart = 0x600;

	private static readonly uint[] s_hostileValues = [0u, 1u, 3u, 0x7FFFFFFFu, 0x80000000u, 0xFFFFFFFFu];

	[TestMethod]
	public void ReadAndReplace_AResourceSectionThatIsTheLast_ThrowsOnlyTheDocumentedExceptions()
	{
		byte[] image = PeImageTestHelpers.Build(
			PeImageTestHelpers.TreeWithIcon(new IconImageSet([PeImageTestHelpers.Square(16, 1), PeImageTestHelpers.Square(32, 2)]))
		);

		AssertOnlyRefusals(image, replacement: new IconImageSet([PeImageTestHelpers.Square(48, 3)]), extraStart: ResourceStart, extraLength: 0x200);
	}

	[TestMethod]
	public void ReadAndReplace_AnyStatedSizeOfTheOptionalHeader_ThrowsOnlyTheDocumentedExceptions()
	{
		byte[] image = PeImageTestHelpers.Build(PeImageTestHelpers.TreeWithIcon(new IconImageSet([PeImageTestHelpers.Square(16, 1)])));
		IconImageSet replacement = new([PeImageTestHelpers.Square(48, 3)]);

		int coffHeader = BinaryPrimitives.ReadInt32LittleEndian(image.AsSpan(0x3C)) + 4;
		List<string> failures = [];

		// The section table starts after the optional header by the size that the file states, so a forged size points it anywhere.
		for (int size = 0; size <= ushort.MaxValue; size++)
		{
			byte[] mutated = (byte[])image.Clone();
			BinaryPrimitives.WriteUInt16LittleEndian(mutated.AsSpan(coffHeader + 16), (ushort)size);

			Probe(failures, $"Read with a size of 0x{size:X}", () => ExecutableIconReader.Read(mutated));
			Probe(failures, $"Replace with a size of 0x{size:X}", () => ExecutableIconWriter.Replace(mutated, replacement));
		}

		Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(20)));
	}

	[TestMethod]
	public void ReadAndReplace_AResourceSectionThatMustMoveBehindTheLastSection_ThrowsOnlyTheDocumentedExceptions()
	{
		var layout = new StubPeLayout
		{
			RelocVirtualAddress = 0x3000,
			Checksum = true,
			Overlay = new byte[64],
		};

		byte[] image = PeImageTestHelpers.Build(PeImageTestHelpers.TreeWithIcon(new IconImageSet([PeImageTestHelpers.Square(16, 1)])), layout);
		var replacement = new IconImageSet([new IconImage(width: 48, height: 48, bitsPerPixel: 32, data: new byte[6000])]);

		int relocStart = image.Length - 0x200 - 64;

		AssertOnlyRefusals(image, replacement, extraStart: ResourceStart, extraLength: 0x100);
		AssertOnlyRefusals(image, replacement, extraStart: relocStart, extraLength: 0x40);
	}

	[TestMethod]
	public void ReadAndReplace_HeadersThatMustGrow_ThrowsOnlyTheDocumentedExceptions()
	{
		var layout = new StubPeLayout
		{
			FullHeaders = true,
			RelocVirtualAddress = StubPeLayout.DirectlyAfterResources,
			Checksum = true,
			Overlay = new byte[64],
		};

		byte[] image = PeImageTestHelpers.Build(PeImageTestHelpers.TreeWithIcon(new IconImageSet([PeImageTestHelpers.Square(16, 1)])), layout);
		var replacement = new IconImageSet([new IconImage(width: 48, height: 48, bitsPerPixel: 32, data: new byte[6000])]);

		int relocStart = image.Length - 0x200 - 64;

		AssertOnlyRefusals(image, replacement, extraStart: ResourceStart - 0x200, extraLength: 0x100);
		AssertOnlyRefusals(image, replacement, extraStart: relocStart, extraLength: 0x40);
	}

	[TestMethod]
	public void ReadAndReplace_SectionsThatMustMoveUp_ThrowsOnlyTheDocumentedExceptions()
	{
		var layout = new StubPeLayout
		{
			Pe32 = true,
			Flat = true,
			BaseRelocations = true,
			RelocVirtualAddress = StubPeLayout.DirectlyAfterResources,
			Checksum = true,
		};

		byte[] image = PeImageTestHelpers.Build(PeImageTestHelpers.TreeWithIcon(new IconImageSet([PeImageTestHelpers.Square(16, 1)])), layout);
		var replacement = new IconImageSet([new IconImage(width: 48, height: 48, bitsPerPixel: 32, data: new byte[6000])]);

		int relocStart = image.Length - 0x200;

		AssertOnlyRefusals(image, replacement, extraStart: ResourceStart - 0x200, extraLength: 0x100);
		AssertOnlyRefusals(image, replacement, extraStart: relocStart, extraLength: 0x40);
	}

	private static void AssertOnlyRefusals(byte[] image, IconImageSet replacement, int extraStart, int extraLength)
	{
		List<string> failures = [];

		foreach (
			int offset in Enumerable.Range(0, HeadersEnd / 4).Concat(Enumerable.Range(extraStart / 4, extraLength / 4)).Select(index => index * 4)
		)
		{
			foreach (uint value in s_hostileValues)
			{
				byte[] mutated = (byte[])image.Clone();
				BinaryPrimitives.WriteUInt32LittleEndian(mutated.AsSpan(offset), value);

				Probe(failures, $"Read at 0x{offset:X} = 0x{value:X}", () => ExecutableIconReader.Read(mutated));
				Probe(failures, $"Replace at 0x{offset:X} = 0x{value:X}", () => ExecutableIconWriter.Replace(mutated, replacement));
			}
		}

		Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
	}

	private static void Probe(List<string> failures, string label, Action action)
	{
		try
		{
			action();
		}
		catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
		{
			// A refusal the documentation promises.
		}
		catch (Exception exception)
		{
			failures.Add($"{label}: {exception.GetType().Name}: {exception.Message}{exception.StackTrace?.Split('\n')[0]}");
		}
	}
}
