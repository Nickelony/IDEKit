namespace Nickelony.Toolkit.LocalPaths.Tests;

/// <summary>
/// Covers how a path is resolved to the casing on disk: the spelling named wins, a missing segment keeps its casing,
/// and a resolver that keeps listings reads each folder once. Where a test needs two names that differ only in case,
/// it runs in a case-sensitive directory.
/// </summary>
[TestClass]
public sealed class LocalPathCasingResolverTests
{
	private static LocalPathCasingResolver CreateResolver(bool cached) => cached ? new LocalPathCasingResolver() : LocalPathCasingResolver.Uncached;

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void Resolve_PathInAnotherCasing_IsTheSpellingOnDisk(bool cached)
	{
		using var folder = new TemporaryFolder("resolver-");
		string actualFolder = Path.Combine(folder.Path, "EngineX", "SubDir");

		Directory.CreateDirectory(actualFolder);
		File.WriteAllText(Path.Combine(actualFolder, "Script.txt"), string.Empty);

		LocalPathCasingResolver resolver = CreateResolver(cached);

		string resolvedFolder = resolver.Resolve(Path.Combine(folder.Path, "enginex", "SUBDIR"));
		string resolvedFile = resolver.Resolve(Path.Combine(path1: folder.Path, path2: "ENGINEX", path3: "subdir", path4: "script.TXT"));

		Assert.EndsWith(Path.Combine("EngineX", "SubDir"), resolvedFolder);
		Assert.EndsWith(Path.Combine("SubDir", "Script.txt"), resolvedFile);
		Assert.IsTrue(File.Exists(resolvedFile), resolvedFile);
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void Resolve_SegmentThatDoesNotExist_KeepsItsCasingWhileTheParentsAreResolved(bool cached)
	{
		using var folder = new TemporaryFolder("resolver-");

		Directory.CreateDirectory(Path.Combine(folder.Path, "EngineX", "SubDir"));

		string resolved = CreateResolver(cached).Resolve(Path.Combine(folder.Path, "enginex", "subdir", "MISSING.DAT", "Deeper.txt"));

		Assert.EndsWith(Path.Combine(path1: "EngineX", path2: "SubDir", path3: "MISSING.DAT", path4: "Deeper.txt"), resolved);
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void Resolve_HiddenFolder_IsTheSpellingOnDisk(bool cached)
	{
		using var folder = new TemporaryFolder("resolver-");
		DirectoryInfo hidden = Directory.CreateDirectory(Path.Combine(folder.Path, "HiddenDir"));

		hidden.Attributes |= FileAttributes.Hidden;

		Assert.EndsWith(Path.DirectorySeparatorChar + "HiddenDir", CreateResolver(cached).Resolve(Path.Combine(folder.Path, "hiddendir")));
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void Resolve_SegmentWithAWildcard_MatchesOnlyItself(bool cached)
	{
		using var folder = new TemporaryFolder("resolver-");

		File.WriteAllText(Path.Combine(folder.Path, "Script.txt"), string.Empty);

		string resolved = CreateResolver(cached).Resolve(Path.Combine(folder.Path, "*"));

		Assert.EndsWith(Path.DirectorySeparatorChar + "*", resolved);
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void Resolve_FolderThatHoldsTwoSpellings_TakesTheOneNamed(bool cached)
	{
		using var folder = TemporaryFolder.CreateCaseSensitive("resolver-");

		File.WriteAllText(Path.Combine(folder.Path, "Script.txt"), "upper");
		File.WriteAllText(Path.Combine(folder.Path, "script.txt"), "lower");

		LocalPathCasingResolver resolver = CreateResolver(cached);

		Assert.AreEqual("script.txt", Path.GetFileName(resolver.Resolve(Path.Combine(folder.Path, "script.txt"))));
		Assert.AreEqual("Script.txt", Path.GetFileName(resolver.Resolve(Path.Combine(folder.Path, "Script.txt"))));

		Assert.AreEqual(
			"Script.txt",
			Path.GetFileName(resolver.Resolve(Path.Combine(folder.Path, "SCRIPT.TXT"))),
			"The ordinal-first spelling wins."
		);
	}

	[TestMethod]
	[DataRow(true, "")]
	[DataRow(true, "   ")]
	[DataRow(true, "relative.txt")]
	[DataRow(true, "sub/relative.txt")]
	[DataRow(true, ".")]
	[DataRow(false, "")]
	[DataRow(false, "   ")]
	[DataRow(false, "relative.txt")]
	[DataRow(false, "sub/relative.txt")]
	[DataRow(false, ".")]
	public void Resolve_PathThatIsEmptyOrNotFullyQualified_ThrowsArgumentException(bool cached, string path)
	{
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => CreateResolver(cached).Resolve(path));
		Assert.AreEqual("path", exception.ParamName);
	}

	[TestMethod]
	[DataRow(true, "")]
	[DataRow(true, ".")]
	[DataRow(true, "relative")]
	[DataRow(false, "")]
	[DataRow(false, ".")]
	[DataRow(false, "relative")]
	public void ResolveEntry_FolderThatIsEmptyOrNotFullyQualified_ThrowsArgumentException(bool cached, string folderPath)
	{
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => CreateResolver(cached).ResolveEntry(folderPath, "a.txt"));
		Assert.AreEqual("folderPath", exception.ParamName);
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void Resolve_FullyQualifiedPathThatIsNotValidOnThisPlatform_IsReturnedUnchanged(bool cached)
	{
		string invalid = Path.Combine(Path.GetPathRoot(Path.GetTempPath())!, "folder", "na\0me");
		Assert.AreEqual(invalid, CreateResolver(cached).Resolve(invalid));
	}

	[TestMethod]
	public void Resolve_NullPath_ThrowsArgumentNullException() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => LocalPathCasingResolver.Uncached.Resolve(null!));

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void ResolveEntry_NameInAnotherCasing_IsThePathOfTheEntryOnDisk(bool cached)
	{
		using var folder = new TemporaryFolder("resolver-");

		File.WriteAllText(Path.Combine(folder.Path, "Script.txt"), string.Empty);

		Assert.AreEqual(Path.Combine(folder.Path, "Script.txt"), CreateResolver(cached).ResolveEntry(folder.Path, "SCRIPT.txt"));
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void ResolveEntry_NameNoEntryHas_KeepsTheNameAsWritten(bool cached)
	{
		using var folder = new TemporaryFolder("resolver-");

		File.WriteAllText(Path.Combine(folder.Path, "Script.txt"), string.Empty);

		Assert.AreEqual(Path.Combine(folder.Path, "Other.txt"), CreateResolver(cached).ResolveEntry(folder.Path, "Other.txt"));
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void ResolveEntry_FolderThatDoesNotExist_KeepsTheNameAsWritten(bool cached)
	{
		using var folder = new TemporaryFolder("resolver-");
		string missing = Path.Combine(folder.Path, "Missing");

		Assert.AreEqual(Path.Combine(missing, "a.txt"), CreateResolver(cached).ResolveEntry(missing, "a.txt"));
	}

	[TestMethod]
	public void ResolveEntry_NullArgument_ThrowsArgumentNullException()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => LocalPathCasingResolver.Uncached.ResolveEntry(null!, "a.txt"));
		Assert.ThrowsExactly<ArgumentNullException>(() => LocalPathCasingResolver.Uncached.ResolveEntry("folder", null!));
	}

	[TestMethod]
	public void Resolve_SeveralPathsBelowOneFolder_ListsEachFolderOnce()
	{
		using var folder = new TemporaryFolder("resolver-");

		Directory.CreateDirectory(Path.Combine(folder.Path, "sub"));
		Directory.CreateDirectory(Path.Combine(folder.Path, "other"));

		File.WriteAllText(Path.Combine(folder.Path, "sub", "A.txt"), string.Empty);
		File.WriteAllText(Path.Combine(folder.Path, "sub", "B.txt"), string.Empty);
		File.WriteAllText(Path.Combine(folder.Path, "Top.txt"), string.Empty);
		File.WriteAllText(Path.Combine(folder.Path, "other", "C.txt"), string.Empty);

		var resolver = new LocalPathCasingResolver();

		string first = resolver.Resolve(Path.Combine(folder.Path, "SUB", "a.txt"));
		int listedForFirst = resolver.ListingCount;

		string second = resolver.Resolve(Path.Combine(folder.Path, "sub", "B.TXT"));
		string third = resolver.Resolve(Path.Combine(folder.Path, "top.txt"));

		Assert.AreEqual(listedForFirst, resolver.ListingCount, "Paths below folders already listed read no listing.");

		string fourth = resolver.Resolve(Path.Combine(folder.Path, "OTHER", "c.txt"));

		Assert.AreEqual(listedForFirst + 1, resolver.ListingCount, "A path below a new folder lists that folder alone.");

		Assert.EndsWith(Path.Combine("sub", "A.txt"), first);
		Assert.EndsWith(Path.Combine("sub", "B.txt"), second);
		Assert.EndsWith(Path.DirectorySeparatorChar + "Top.txt", third);
		Assert.EndsWith(Path.Combine("other", "C.txt"), fourth);
	}

	[TestMethod]
	public void Resolve_FolderThatCannotBeListed_IsTriedOnce()
	{
		using var folder = new TemporaryFolder("resolver-");
		var resolver = new LocalPathCasingResolver();

		string first = resolver.Resolve(Path.Combine(folder.Path, "Missing", "A.txt"));
		int listedForFirst = resolver.ListingCount;

		string second = resolver.Resolve(Path.Combine(folder.Path, "Missing", "B.txt"));

		Assert.AreEqual(listedForFirst, resolver.ListingCount, "A folder that cannot be listed is remembered as such.");
		Assert.EndsWith(Path.Combine("Missing", "A.txt"), first);
		Assert.EndsWith(Path.Combine("Missing", "B.txt"), second);
	}

	[TestMethod]
	public void Resolve_UncachedResolverUsedFromSeveralThreads_ResolvesEveryPath()
	{
		using var folder = new TemporaryFolder("resolver-");

		Directory.CreateDirectory(Path.Combine(folder.Path, "EngineX", "SubDir"));
		File.WriteAllText(Path.Combine(path1: folder.Path, path2: "EngineX", path3: "SubDir", path4: "Script.txt"), string.Empty);

		string expected = Path.Combine(path1: folder.Path, path2: "EngineX", path3: "SubDir", path4: "Script.txt");
		string requested = Path.Combine(path1: folder.Path, path2: "enginex", path3: "SUBDIR", path4: "script.TXT");

		string[] resolved = new string[256];

		Parallel.For(
			fromInclusive: 0,
			toExclusive: resolved.Length,
			parallelOptions: new ParallelOptions { MaxDegreeOfParallelism = 8 },
			body: index => resolved[index] = LocalPathCasingResolver.Uncached.Resolve(requested)
		);

		Assert.IsTrue(resolved.All(path => path == expected), string.Join(", ", resolved.Distinct()));
	}

	[TestMethod]
	public void Resolve_FileCreatedAfterTheListing_IsSeenOnlyByANewResolverAndByTheUncachedOne()
	{
		using var folder = new TemporaryFolder("resolver-");
		string requested = Path.Combine(folder.Path, "data.txt");

		var resolver = new LocalPathCasingResolver();

		Assert.AreEqual("data.txt", Path.GetFileName(resolver.Resolve(requested)));

		File.WriteAllText(Path.Combine(folder.Path, "Data.txt"), string.Empty);

		Assert.AreEqual("data.txt", Path.GetFileName(resolver.Resolve(requested)), "The resolver keeps the listing it read before the file existed.");

		Assert.AreEqual("Data.txt", Path.GetFileName(new LocalPathCasingResolver().Resolve(requested)), "Resolvers share no listing.");
		Assert.AreEqual("Data.txt", Path.GetFileName(LocalPathCasingResolver.Uncached.Resolve(requested)), "The uncached resolver lists on every call.");
	}

	[TestMethod]
	public void ChooseEntry_PrefersTheSpellingNamed()
	{
		string[] names = ["SCRIPT.TXT", "script.txt", "Script.txt"];
		Assert.AreEqual("script.txt", LocalPathCasingResolver.ChooseEntry(names, "script.txt"));
	}

	[TestMethod]
	public void ChooseEntry_WithoutTheSpellingNamed_TakesTheFirstVariantInOrdinalOrder()
	{
		string[] names = ["script.TXT", "Other.txt", "SCRIPT.txt"];

		Assert.AreEqual("SCRIPT.txt", LocalPathCasingResolver.ChooseEntry(names, "Script.txt"));

		Assert.AreEqual(
			"SCRIPT.txt",
			LocalPathCasingResolver.ChooseEntry(names.Reverse(), "Script.txt"),
			"The order of the listing does not change the choice."
		);
	}

	[TestMethod]
	public void ChooseEntry_NameNoEntryHas_IsNull() => Assert.IsNull(LocalPathCasingResolver.ChooseEntry(["script.txt", "Other.txt"], "Missing.txt"));
}
