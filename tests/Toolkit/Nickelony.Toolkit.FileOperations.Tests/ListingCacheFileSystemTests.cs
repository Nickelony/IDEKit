namespace Nickelony.Toolkit.FileOperations.Tests;

[TestClass]
public sealed class ListingCacheFileSystemTests
{
	private readonly FakeWritableFileTree _tree = new(TestPaths.Root, ignoreCase: true);
	private readonly FakeTimeProvider _clock = new();

	[TestMethod]
	public void ReadDirectory_ReadsAFolderOnceUntilTheLifetimeEnds()
	{
		_ = _tree.AddFile("a.txt");

		ListingCacheFileSystem cache = new(_tree, TimeSpan.FromSeconds(2), _clock);

		_ = cache.ReadDirectory(_tree.Root);
		_ = cache.ReadDirectory(_tree.Root);

		Assert.AreEqual(1, _tree.ReadCount);

		_clock.Advance(TimeSpan.FromSeconds(3));
		_ = cache.ReadDirectory(_tree.Root);

		Assert.AreEqual(2, _tree.ReadCount);
	}

	[TestMethod]
	public void ReadDirectory_ListsWhatWasThereWhenItWasRead()
	{
		string file = _tree.AddFile("a.txt");

		ListingCacheFileSystem cache = new(_tree, TimeSpan.FromSeconds(2), _clock);

		_ = cache.ReadDirectory(_tree.Root);
		_ = _tree.AddFile("b.txt");

		Assert.AreSequenceEqual([file], [.. cache.ReadDirectory(_tree.Root).Select(entry => entry.FilePath)]);
	}

	[TestMethod]
	public void ReadDirectory_OfAFolderThatFails_IsNotRemembered()
	{
		ListingCacheFileSystem cache = new(_tree, TimeSpan.FromSeconds(2), _clock);

		Assert.ThrowsExactly<DirectoryNotFoundException>(() => cache.ReadDirectory(_tree.PathOf("missing")));

		_ = _tree.AddFolder("missing");

		Assert.IsEmpty(cache.ReadDirectory(_tree.PathOf("missing")));
	}
}
