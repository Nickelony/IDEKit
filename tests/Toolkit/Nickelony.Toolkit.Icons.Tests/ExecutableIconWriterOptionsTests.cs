namespace Nickelony.Toolkit.Icons.Tests;

/// <summary>Covers the choice of the group id and the first image id of an icon written into an executable.</summary>
[TestClass]
public sealed class ExecutableIconWriterOptionsTests
{
	private static IconImageSet Icon(byte fill, params int[] sizes) => new(sizes.Select(size => PeImageTestHelpers.Square(size, fill)));

	private static byte[] ImageWithGroups()
	{
		var tree = new ResourceDirectory();

		IconResources.Replace(tree, Icon(1, 16, 32), new ExecutableIconWriteOptions { GroupId = 3, FirstImageId = 1 });
		IconResources.Replace(tree, Icon(2, 48, 64), new ExecutableIconWriteOptions { GroupId = 5, FirstImageId = 10 });

		return PeImageTestHelpers.Build(tree);
	}

	[TestMethod]
	public void Default_ChoosesNeitherId()
	{
		Assert.IsNull(ExecutableIconWriteOptions.Default.GroupId);
		Assert.IsNull(ExecutableIconWriteOptions.Default.FirstImageId);
	}

	[TestMethod]
	[DataRow(0)]
	[DataRow(65536)]
	[DataRow(-1)]
	public void GroupId_AnIdOutsideTheRange_ThrowsArgumentOutOfRange(int id) =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new ExecutableIconWriteOptions { GroupId = id });

	[TestMethod]
	[DataRow(0)]
	[DataRow(65536)]
	public void FirstImageId_AnIdOutsideTheRange_ThrowsArgumentOutOfRange(int id) =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new ExecutableIconWriteOptions { FirstImageId = id });

	[TestMethod]
	public void Replace_AFileWithoutAnIcon_AddsGroupOneWithImagesOneToN()
	{
		byte[] changed = ExecutableIconWriter.Replace(PeImageTestHelpers.Build(new ResourceDirectory()), Icon(1, 16, 32, 48));

		var groups = PeImageTestHelpers.Groups(changed);

		Assert.AreSequenceEqual(new[] { 1 }, groups.Keys.ToArray());
		Assert.AreSequenceEqual(new[] { 1, 2, 3 }, groups[1].ImageIds);
		Assert.AreEqual(0, groups[1].Language);
	}

	[TestMethod]
	public void Replace_WithAGroupIdAndAFirstImageId_WritesThemAndKeepsTheOtherGroups()
	{
		byte[] changed = ExecutableIconWriter.Replace(ImageWithGroups(), Icon(9, 24, 256), new ExecutableIconWriteOptions { GroupId = 7, FirstImageId = 100 });

		var groups = PeImageTestHelpers.Groups(changed);

		Assert.AreSequenceEqual(new[] { 3, 5, 7 }, groups.Keys.ToArray());
		Assert.AreSequenceEqual(new[] { 1, 2 }, groups[3].ImageIds);
		Assert.AreSequenceEqual(new[] { 10, 11 }, groups[5].ImageIds);
		Assert.AreSequenceEqual(new[] { 100, 101 }, groups[7].ImageIds);
		Assert.AreSequenceEqual(new[] { 1, 2, 10, 11, 100, 101 }, PeImageTestHelpers.IconIds(changed));
	}

	[TestMethod]
	public void Replace_AnExistingGroupId_ReplacesThatGroupAndItsImagesOnly()
	{
		byte[] changed = ExecutableIconWriter.Replace(ImageWithGroups(), Icon(9, 128), new ExecutableIconWriteOptions { GroupId = 5, FirstImageId = 20 });

		var groups = PeImageTestHelpers.Groups(changed);

		Assert.AreSequenceEqual(new[] { 3, 5 }, groups.Keys.ToArray());
		Assert.AreSequenceEqual(new[] { 1, 2 }, groups[3].ImageIds);
		Assert.AreSequenceEqual(new[] { 20 }, groups[5].ImageIds);
		Assert.AreSequenceEqual(new[] { 1, 2, 20 }, PeImageTestHelpers.IconIds(changed));
	}

	[TestMethod]
	public void Replace_AGroupIdBelowTheOthers_BecomesTheApplicationIcon()
	{
		byte[] changed = ExecutableIconWriter.Replace(ImageWithGroups(), Icon(9, 128), new ExecutableIconWriteOptions { GroupId = 1, FirstImageId = 50 });

		IconImageSet? icon = ExecutableIconReader.Read(changed);

		Assert.IsNotNull(icon);
		Assert.HasCount(1, icon);
		Assert.AreEqual(128, icon[0].Width);
		Assert.AreSequenceEqual(new[] { 1, 3, 5 }, PeImageTestHelpers.Groups(changed).Keys.ToArray());
	}

	[TestMethod]
	public void Replace_AGroupIdAboveTheOthers_LeavesTheApplicationIconAlone()
	{
		byte[] changed = ExecutableIconWriter.Replace(ImageWithGroups(), Icon(9, 128), new ExecutableIconWriteOptions { GroupId = 9 });

		Assert.HasCount(2, ExecutableIconReader.Read(changed)!);
		Assert.AreEqual(16, ExecutableIconReader.Read(changed)![0].Width);
	}

	[TestMethod]
	public void Replace_ANewGroup_TakesTheLanguageOfTheFirstExistingGroup()
	{
		ResourceDirectory tree = new();
		ResourceDirectory groups = tree.GetOrAddDirectory(ResourceKey.ForId(14));
		ResourceDirectory languages = new();

		languages.Replace(new ResourceEntry(ResourceKey.ForId(0x409), new ResourceLeaf(new byte[6], 0)));
		groups.Replace(new ResourceEntry(ResourceKey.ForId(3), languages));

		byte[] changed = ExecutableIconWriter.Replace(PeImageTestHelpers.Build(tree), Icon(1, 32), new ExecutableIconWriteOptions { GroupId = 8 });

		Assert.AreEqual(0x409, PeImageTestHelpers.Groups(changed)[8].Language);
	}

	[TestMethod]
	public void Replace_AFirstImageIdThatAnotherGroupUses_ThrowsArgumentException()
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			ExecutableIconWriter.Replace(ImageWithGroups(), Icon(9, 128), new ExecutableIconWriteOptions { GroupId = 7, FirstImageId = 10 })
		);
	}

	[TestMethod]
	public void Replace_ImageIdsPastTheLimit_ThrowsArgumentException()
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			ExecutableIconWriter.Replace(ImageWithGroups(), Icon(9, 16, 32), new ExecutableIconWriteOptions { FirstImageId = 65535 })
		);
	}

	[TestMethod]
	public void Replace_NoOptions_BehavesAsTheDefaultOptions()
	{
		byte[] image = ImageWithGroups();

		Assert.AreSequenceEqual(
			ExecutableIconWriter.Replace(image, Icon(9, 16), ExecutableIconWriteOptions.Default),
			ExecutableIconWriter.Replace(image, Icon(9, 16))
		);
	}

	[TestMethod]
	public async Task ReplaceAsync_WithOptions_WritesThemToTheFile()
	{
		string path = Path.Combine(Path.GetTempPath(), $"icons-{Guid.NewGuid():N}.exe");
		await File.WriteAllBytesAsync(path, ImageWithGroups(), TestContext.CancellationToken);

		try
		{
			await ExecutableIconWriter.ReplaceAsync(path, icon: Icon(9, 64), options: new ExecutableIconWriteOptions { GroupId = 2, FirstImageId = 30 }, cancellationToken: TestContext.CancellationToken);

			var groups = PeImageTestHelpers.Groups(await File.ReadAllBytesAsync(path, TestContext.CancellationToken));

			Assert.AreSequenceEqual(new[] { 30 }, groups[2].ImageIds);
		}
		finally
		{
			File.Delete(path);
		}
	}

	public required TestContext TestContext { get; set; }
}
