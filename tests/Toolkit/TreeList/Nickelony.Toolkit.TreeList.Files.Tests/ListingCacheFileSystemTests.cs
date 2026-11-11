namespace Nickelony.Toolkit.TreeList.Files.Tests;

[TestClass]
public sealed class ListingCacheFileSystemTests
{
	private readonly FakeWritableFileTree _tree = new(TestPaths.Root, ignoreCase: true);
	private readonly FakeTimeProvider _clock = new();

	[TestMethod]
	public void ReadFolder_ReadsAFolderOnceUntilTheLifetimeEnds()
	{
		_ = _tree.AddFile("a.txt");

		ListingCacheFileSystem cache = new(_tree, TimeSpan.FromSeconds(2), _clock);

		_ = cache.ReadFolder(_tree.Root);
		_ = cache.ReadFolder(_tree.Root);

		Assert.AreEqual(1, _tree.ReadCount);

		_clock.Advance(TimeSpan.FromSeconds(3));
		_ = cache.ReadFolder(_tree.Root);

		Assert.AreEqual(2, _tree.ReadCount);
	}

	[TestMethod]
	public void ReadFolder_ListsWhatWasThereWhenItWasRead()
	{
		string file = _tree.AddFile("a.txt");

		ListingCacheFileSystem cache = new(_tree, TimeSpan.FromSeconds(2), _clock);

		_ = cache.ReadFolder(_tree.Root);
		_ = _tree.AddFile("b.txt");

		CollectionAssert.AreEqual(new[] { file }, cache.ReadFolder(_tree.Root).Select(entry => entry.Path).ToArray());
	}

	[TestMethod]
	public void ReadFolder_OfAFolderThatFails_IsNotRemembered()
	{
		ListingCacheFileSystem cache = new(_tree, TimeSpan.FromSeconds(2), _clock);

		Assert.ThrowsExactly<DirectoryNotFoundException>(() => cache.ReadFolder(_tree.PathOf("missing")));

		_ = _tree.AddFolder("missing");

		Assert.IsEmpty(cache.ReadFolder(_tree.PathOf("missing")));
	}
}
