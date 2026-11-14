namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>Covers which icon the reader returns and how it refuses what is no executable.</summary>
[TestClass]
public sealed class ExecutableIconReaderTests
{
	[TestMethod]
	public void Read_TwoGroupIcons_ReturnsTheFirstOne()
	{
		ResourceDirectory tree = PeImageTestHelpers.TreeWithIcon(new IconImageSet([PeImageTestHelpers.Square(16, 1), PeImageTestHelpers.Square(32, 2)]));
		ResourceDirectory groups = tree.FindDirectory(ResourceKey.ForId(14))!;

		var secondLanguages = new ResourceDirectory();

		secondLanguages.Replace(new ResourceEntry(ResourceKey.ForId(0), new ResourceLeaf(new byte[6] { 0, 0, 1, 0, 0, 0 }, 0)));
		groups.Replace(new ResourceEntry(ResourceKey.ForId(200), secondLanguages));

		IconImageSet? icon = ExecutableIconReader.Read(PeImageTestHelpers.Build(tree));

		Assert.IsNotNull(icon);
		Assert.HasCount(2, icon);
		Assert.AreEqual(16, icon[0].Width);
		Assert.AreEqual(32, icon[1].Width);
	}

	[TestMethod]
	public void Read_AnImageWithoutResources_ReturnsNull() => Assert.IsNull(ExecutableIconReader.Read(PeImageTestHelpers.Build(null)));

	[TestMethod]
	public void Read_APngImage_TakesItsSizeFromThePng()
	{
		byte[] png = new byte[40];
		new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(png, 0);

		png[19] = 48;
		png[23] = 48;
		png[24] = 8;
		png[25] = 6;

		byte[] image = PeImageTestHelpers.Build(PeImageTestHelpers.TreeWithIcon(new IconImageSet([new IconImage(width: 256, height: 256, bitsPerPixel: 0, data: png)])));
		IconImageSet? icon = ExecutableIconReader.Read(image);

		Assert.IsTrue(icon![0].IsPng);
		Assert.AreEqual(48, icon[0].Width);
		Assert.AreEqual(32, icon[0].BitsPerPixel);
	}

	[TestMethod]
	public void Read_AnIconImageResourceWithNoData_ThrowsInvalidData()
	{
		ResourceDirectory tree = PeImageTestHelpers.TreeWithIcon(new IconImageSet([PeImageTestHelpers.Square(16, 1)]));
		ResourceDirectory icons = tree.FindDirectory(ResourceKey.ForId(3))!;

		var languages = new ResourceDirectory();

		languages.Replace(new ResourceEntry(ResourceKey.ForId(0), new ResourceLeaf([], 0)));
		icons.Replace(new ResourceEntry(icons.Entries[0].Key, languages));

		Assert.ThrowsExactly<InvalidDataException>(() => ExecutableIconReader.Read(PeImageTestHelpers.Build(tree)));
	}

	[TestMethod]
	public void Read_BytesThatAreNoPeImage_ThrowsInvalidData() =>
		Assert.ThrowsExactly<InvalidDataException>(() => ExecutableIconReader.Read(new byte[] { 0x4D, 0x5A, 0, 0 }));

	[TestMethod]
	public void Read_ABlankPath_ThrowsArgumentException() => Assert.ThrowsExactly<ArgumentException>(() => ExecutableIconReader.Read(" "));

	[TestMethod]
	public void Read_ResourceDataOutsideTheSection_ThrowsInvalidData()
	{
		byte[] image = PeImageTestHelpers.Build(PeImageTestHelpers.TreeWithIcon(new IconImageSet([PeImageTestHelpers.Square(16, 1)])));
		byte[] rsrc = PeImageTestHelpers.ReadSection(image, ".rsrc");

		int start = image.AsSpan().IndexOf(rsrc.AsSpan(0, 64));

		Array.Fill(array: image, value: (byte)0xFF, startIndex: start + 20, count: 4);

		Assert.ThrowsExactly<InvalidDataException>(() => ExecutableIconReader.Read(image));
	}
}
