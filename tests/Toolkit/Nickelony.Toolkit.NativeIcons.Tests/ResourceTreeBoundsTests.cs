using System.Diagnostics;

namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>
/// Covers the trees that a crafted executable lists: a bounded parse refuses them at once, where one entry that is
/// listed many times would otherwise be parsed and kept as many times.
/// </summary>
/// <remarks>
/// A test that takes the old parse as input would run for minutes and fill the memory, so the tests that need a
/// regression to fail rather than hang carry a timeout.
/// </remarks>
[TestClass]
public sealed class ResourceTreeBoundsTests
{
	private const int RepeatedEntries = 2700;
	private const int MaxMilliseconds = 1000;

	public required TestContext TestContext { get; set; }

	private static readonly IconImageSet s_icon = new([PeImageTestHelpers.Square(16, 1)]);

	[TestMethod]
	[Timeout(10000)]
	public void Read_EveryEntryOfThreeLevelsListsOneSubdirectory_ThrowsInvalidDataQuickly()
	{
		byte[] image = PeImageTestHelpers.BuildWithSection(ResourceTreeTestHelpers.RepeatedSubdirectories(RepeatedEntries));

		long elapsed = TimeRefusal(() => ExecutableIconReader.Read(image), out InvalidDataException refusal);

		TestContext.WriteLine($"The reader refused the repeated subdirectories in {elapsed} ms: {refusal.Message}");

		Assert.Contains("listed more than once", refusal.Message);
		Assert.IsLessThan(MaxMilliseconds, elapsed);
	}

	[TestMethod]
	[Timeout(10000)]
	public void Read_APathWhoseEntriesListOneSubdirectory_ThrowsInvalidDataQuickly()
	{
		using var folder = new TemporaryFolder("tree-");
		string path = folder.GetFilePath("repeated.exe");

		File.WriteAllBytes(path, PeImageTestHelpers.BuildWithSection(ResourceTreeTestHelpers.RepeatedSubdirectories(RepeatedEntries)));

		long elapsed = TimeRefusal(() => ExecutableIconReader.Read(path), out InvalidDataException refusal);

		Assert.Contains("listed more than once", refusal.Message);
		Assert.IsLessThan(MaxMilliseconds, elapsed);
	}

	[TestMethod]
	[Timeout(10000)]
	public void Replace_EveryEntryOfThreeLevelsListsOneSubdirectory_ThrowsInvalidDataQuickly()
	{
		byte[] image = PeImageTestHelpers.BuildWithSection(ResourceTreeTestHelpers.RepeatedSubdirectories(RepeatedEntries));

		long elapsed = TimeRefusal(() => ExecutableIconWriter.Replace(image, s_icon), out InvalidDataException refusal);

		TestContext.WriteLine($"The writer refused the repeated subdirectories in {elapsed} ms: {refusal.Message}");

		Assert.Contains("listed more than once", refusal.Message);
		Assert.IsLessThan(MaxMilliseconds, elapsed);
	}

	[TestMethod]
	[Timeout(10000)]
	public void Parse_ASubdirectoryThatListsTheRoot_ThrowsInvalidData()
	{
		byte[] section = ResourceTreeTestHelpers.SubdirectoryThatListsTheRoot();

		var refusal = Assert.ThrowsExactly<InvalidDataException>(() => ResourceDirectory.Parse(section, PeImageTestHelpers.ResourceAddress, 0));

		Assert.Contains("listed more than once", refusal.Message);
	}

	[TestMethod]
	[Timeout(10000)]
	public void Read_DirectoriesWhoseTablesOverlapAndListMoreEntriesThanTheSectionHolds_ThrowsInvalidData()
	{
		byte[] image = PeImageTestHelpers.BuildWithSection(ResourceTreeTestHelpers.OverlappingDirectories());

		var refusal = Assert.ThrowsExactly<InvalidDataException>(() => ExecutableIconReader.Read(image));

		Assert.Contains("more entries than its section holds", refusal.Message);
	}

	[TestMethod]
	[Timeout(10000)]
	public void Replace_DirectoriesWhoseTablesOverlapAndListMoreEntriesThanTheSectionHolds_ThrowsInvalidData()
	{
		byte[] image = PeImageTestHelpers.BuildWithSection(ResourceTreeTestHelpers.OverlappingDirectories());

		var refusal = Assert.ThrowsExactly<InvalidDataException>(() => ExecutableIconWriter.Replace(image, s_icon));

		Assert.Contains("more entries than its section holds", refusal.Message);
	}

	[TestMethod]
	[Timeout(10000)]
	public void Parse_DataEntriesThatTogetherHoldMoreThanTheSection_ThrowsInvalidData()
	{
		byte[] section = ResourceTreeTestHelpers.DistinctDataEntriesOfOnePayload(entries: 9, size: 8192);

		var refusal = Assert.ThrowsExactly<InvalidDataException>(() => ResourceDirectory.Parse(section, PeImageTestHelpers.ResourceAddress, 0));

		Assert.Contains("more data than", refusal.Message);
	}

	[TestMethod]
	[Timeout(10000)]
	public void Parse_DataEntriesThatTogetherHoldTheSection_ParsesEveryEntry()
	{
		byte[] section = ResourceTreeTestHelpers.DistinctDataEntriesOfOnePayload(entries: 8, size: 8192);

		ResourceDirectory root = ResourceDirectory.Parse(section, PeImageTestHelpers.ResourceAddress, 0);

		Assert.HasCount(8, root.Entries);
	}

	[TestMethod]
	[Timeout(10000)]
	public void Parse_NamesThatOverlapAndTogetherAreLongerThanTheSection_ThrowsInvalidData()
	{
		byte[] section = ResourceTreeTestHelpers.OverlappingNames(entries: 1000);

		var refusal = Assert.ThrowsExactly<InvalidDataException>(() => ResourceDirectory.Parse(section, PeImageTestHelpers.ResourceAddress, 0));

		Assert.Contains("names are longer than", refusal.Message);
	}

	[TestMethod]
	[Timeout(10000)]
	public void Parse_OneDataEntryUnderManyDirectories_KeepsOneCopyOfItsPayload()
	{
		byte[] section = ResourceTreeTestHelpers.OneDataEntryUnderManyDirectories(entries: 1000, size: 4096);

		ResourceDirectory root = ResourceDirectory.Parse(section, PeImageTestHelpers.ResourceAddress, 0);

		ResourceLeaf first = root.Entries[0].Directory!.Entries[0].Leaf!;

		Assert.HasCount(1000, root.Entries);
		Assert.AreEqual(4096, first.Data.Length);
		Assert.IsTrue(root.Entries.All(entry => ReferenceEquals(entry.Directory!.Entries[0].Leaf, first)));
	}

	[TestMethod]
	[Timeout(10000)]
	public void Serialize_ADataEntryThatManyDirectoriesList_WritesItOnce()
	{
		byte[] section = ResourceTreeTestHelpers.OneDataEntryUnderManyDirectories(entries: 1000, size: 4096);

		ResourceDirectory root = ResourceDirectory.Parse(section, PeImageTestHelpers.ResourceAddress, 0);

		byte[] written = root.Serialize(PeImageTestHelpers.ResourceAddress);

		Assert.IsLessThan(2 * ResourceTreeTestHelpers.SectionLength, written.Length);

		ResourceDirectory again = ResourceDirectory.Parse(written, PeImageTestHelpers.ResourceAddress, 0);

		Assert.HasCount(1000, again.Entries);
		Assert.AreEqual(4096, again.Entries[999].Directory!.Entries[0].Leaf!.Data.Length);
	}

	[TestMethod]
	public void Serialize_ALeafThatTwoEntriesShare_WritesItOnce()
	{
		var leaf = new ResourceLeaf(new byte[100], 0);

		var shared = new ResourceDirectory();
		var single = new ResourceDirectory();

		ResourceDirectory sharedLanguages = shared.GetOrAddDirectory(ResourceKey.ForId(1));
		ResourceDirectory singleLanguages = single.GetOrAddDirectory(ResourceKey.ForId(1));

		sharedLanguages.Replace(new ResourceEntry(ResourceKey.ForId(1), leaf));
		sharedLanguages.Replace(new ResourceEntry(ResourceKey.ForId(2), leaf));
		singleLanguages.Replace(new ResourceEntry(ResourceKey.ForId(1), leaf));

		int extra = shared.Serialize(0).Length - single.Serialize(0).Length;

		Assert.AreEqual(8, extra, "The second entry costs one slot of the table, and no second copy of the payload.");
	}

	[TestMethod]
	public void Read_AnotherResourceTypeWithABrokenSubtree_IsNotEntered()
	{
		byte[] image = PeImageTestHelpers.BuildWithSection(ResourceTreeTestHelpers.BrokenSubtreeOfAnotherType());

		Assert.IsNull(ExecutableIconReader.Read(image));
		Assert.ThrowsExactly<InvalidDataException>(() => ExecutableIconWriter.Replace(image, s_icon));
	}

	private static long TimeRefusal(Action action, out InvalidDataException refusal)
	{
		var watch = Stopwatch.StartNew();

		refusal = Assert.ThrowsExactly<InvalidDataException>(action);

		return watch.ElapsedMilliseconds;
	}
}
