using System.Diagnostics;

namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>
/// Covers the trees whose cost grows with the product of two counts that a crafted file sets, in the lookup of the icons of a
/// group and in the replacement of a group.
/// </summary>
[TestClass]
public sealed class IconResourcesScalingTests
{
	private const int MaxMilliseconds = 1000;

	private static readonly IconImageSet s_icon = new([PeImageTestHelpers.Square(16, 1)]);

	public required TestContext TestContext { get; set; }

	[TestMethod]
	[Timeout(30000)]
	public void Read_ManyImagesThatNameAnIconThatIsNotThere_ReturnsNullQuickly()
	{
		byte[] image = PeImageTestHelpers.BuildWithSection(ResourceTreeTestHelpers.ImagesOfAnIconThatIsNotThere());

		var watch = Stopwatch.StartNew();
		IconImageSet? icon = ExecutableIconReader.Read(image);

		TestContext.WriteLine($"The lookup of 65,535 images took {watch.ElapsedMilliseconds} ms.");

		Assert.IsNull(icon);
		Assert.IsLessThan(MaxMilliseconds, watch.ElapsedMilliseconds);
	}

	[TestMethod]
	[Timeout(30000)]
	public void Replace_ManyGroupsThatShareOneGroupIcon_ReadsTheSharedGroupOnce()
	{
		byte[] image = PeImageTestHelpers.BuildWithSection(ResourceTreeTestHelpers.GroupsThatShareOneGroupIcon(groups: 3000));

		long elapsed = TimeReplace(image);

		Assert.IsLessThan(MaxMilliseconds, elapsed);
	}

	[TestMethod]
	[Timeout(30000)]
	public void Replace_IconIdsThatAreAllTakenBehindNamedEntries_FindsAFreeIdQuickly()
	{
		byte[] image = PeImageTestHelpers.BuildWithSection(ResourceTreeTestHelpers.IconIdsBehindNamedEntries(ids: 32768));

		long elapsed = TimeReplace(image);

		Assert.IsLessThan(MaxMilliseconds, elapsed);
	}

	[TestMethod]
	[Timeout(30000)]
	public void Replace_AGroupIconThatListsEveryIconOfTheFile_RemovesThemQuickly()
	{
		byte[] image = PeImageTestHelpers.BuildWithSection(ResourceTreeTestHelpers.GroupIconThatListsEveryIcon(ids: 50000));

		long elapsed = TimeReplace(image);

		Assert.IsLessThan(MaxMilliseconds, elapsed);
	}

	private long TimeReplace(byte[] image)
	{
		var watch = Stopwatch.StartNew();

		byte[] changed = ExecutableIconWriter.Replace(image, s_icon);
		long elapsed = watch.ElapsedMilliseconds;

		TestContext.WriteLine($"The replacement took {elapsed} ms.");

		Assert.HasCount(1, ExecutableIconReader.Read(changed)!);

		return elapsed;
	}
}
