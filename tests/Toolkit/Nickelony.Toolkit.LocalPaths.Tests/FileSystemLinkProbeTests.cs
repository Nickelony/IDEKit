using System.IO.Enumeration;

namespace Nickelony.Toolkit.LocalPaths.Tests;

[TestClass]
public sealed class FileSystemLinkProbeTests
{
	private static string[] ListLinks(string folder)
	{
		// No attribute is skipped, so the enumeration reaches the links that the probe has to tell from the other entries.
		var options = new EnumerationOptions { AttributesToSkip = 0 };

		return
		[
			.. new FileSystemEnumerable<string>(folder, static (ref FileSystemEntry entry) => entry.FileName.ToString(), options)
			{
				ShouldIncludePredicate = static (ref FileSystemEntry entry) => FileSystemLinkProbe.IsLink(ref entry),
			}.Order(StringComparer.Ordinal),
		];
	}

	[TestMethod]
	public void IsLink_ForAnOrdinaryFileAndFolder_IsFalse()
	{
		using var folder = new TemporaryFolder("LinkProbe_");

		string file = Path.Combine(folder.Path, "file.txt");
		File.WriteAllText(file, "content");

		Assert.IsFalse(FileSystemLinkProbe.IsLink(file, File.GetAttributes(file)));
		Assert.IsFalse(FileSystemLinkProbe.IsLink(folder.Path, File.GetAttributes(folder.Path)));
	}

	[TestMethod]
	public void IsLink_ForAnEntryWithTheReparsePointAttributeAndNoLinkTarget_IsFalse()
	{
		using var folder = new TemporaryFolder("LinkProbe_");

		string file = Path.Combine(folder.Path, "file.txt");
		File.WriteAllText(file, "content");

		// A cloud-sync placeholder carries the attribute and has no link target, which an ordinary file stands in for here.
		Assert.IsFalse(FileSystemLinkProbe.IsLink(file, FileAttributes.Archive | FileAttributes.ReparsePoint));
		Assert.IsFalse(FileSystemLinkProbe.IsLink(folder.Path, FileAttributes.Directory | FileAttributes.ReparsePoint));
	}

	[TestMethod]
	public void IsLink_ForAFolderLink_IsTrue()
	{
		using var folder = new LinkedFolder();

		string target = folder.CreateFolder("target");
		string link = folder.CreateFolderLink(folder.PathOf("link"), target);

		Assert.IsTrue(FileSystemLinkProbe.IsLink(link, File.GetAttributes(link)));
		Assert.IsFalse(FileSystemLinkProbe.IsLink(target, File.GetAttributes(target)));
	}

	[TestMethod]
	public void IsLink_ForAFileLink_IsTrue()
	{
		using var folder = new TemporaryFolder("LinkProbe_");

		string target = Path.Combine(folder.Path, "target.txt");
		string link = Path.Combine(folder.Path, "link.txt");

		File.WriteAllText(target, "content");

		if (!TestLinks.TryCreateFileLink(link, target))
			Assert.Inconclusive("The session may not create a symbolic link.");

		Assert.IsTrue(FileSystemLinkProbe.IsLink(link, File.GetAttributes(link)));
		Assert.IsFalse(FileSystemLinkProbe.IsLink(target, File.GetAttributes(target)));
	}

	[TestMethod]
	public void IsLink_ForAnEntryOfAnEnumeration_FindsTheLinksOnly()
	{
		using var folder = new LinkedFolder();

		string target = folder.CreateFolder("target");
		string file = folder.CreateFile("file.txt");

		folder.CreateFolderLink(folder.PathOf("folder-link"), target);

		bool hasFileLink = TestLinks.TryCreateFileLink(folder.PathOf("file-link.txt"), file);

		Assert.AreSequenceEqual(hasFileLink ? ["file-link.txt", "folder-link"] : ["folder-link"], ListLinks(folder.Root));
	}

	[TestMethod]
	public void IsLink_ForAJunctionWhoseReparseDataCannotBeRead_IsTrue()
	{
		if (!OperatingSystem.IsWindows())
			Assert.Inconclusive("Only Windows has a junction.");

		using var folder = new LinkedFolder();

		string target = folder.CreateFolder("target");
		string junction = folder.CreateJunction(folder.PathOf("junction"), target);

		try
		{
			if (!TestLinks.TryDenyAccess(junction))
				Assert.Inconclusive("The session may not deny access to a junction with icacls.");

			// The framework reports such a junction with no link target, so only the reparse tag shows that it is one.
			Assert.IsTrue(FileSystemLinkProbe.IsLink(junction, File.GetAttributes(junction)));
			Assert.IsTrue(ListLinks(folder.Root).Contains("junction"));
			Assert.IsFalse(FileSystemLinkProbe.IsLink(target, File.GetAttributes(target)));
		}
		finally
		{
			// The deny entry denies the delete too, so it goes before the folder removes the junction, whatever the call returned.
			TestLinks.RestoreAccess(junction);
		}
	}

	[TestMethod]
	[DataRow(0xA0000003u, true, DisplayName = "mount point (junction)")]
	[DataRow(0xA000000Cu, true, DisplayName = "symbolic link")]
	[DataRow(0xA000001Du, true, DisplayName = "WSL symbolic link")]
	[DataRow(0xA0000027u, true, DisplayName = "WCI link")]
	[DataRow(0x9000001Au, false, DisplayName = "cloud files placeholder")]
	[DataRow(0x80000013u, false, DisplayName = "deduplication")]
	[DataRow(0x80000017u, false, DisplayName = "Windows Overlay Filter compression")]
	[DataRow(0x8000001Bu, false, DisplayName = "app execution alias")]
	[DataRow(0x9000001Cu, false, DisplayName = "projected file system placeholder")]
	[DataRow(0x9000F01Au, false, DisplayName = "cloud files placeholder variant")]
	[DataRow(0x8000001Eu, false, DisplayName = "Azure File Sync")]
	[DataRow(0x80000023u, false, DisplayName = "AF_UNIX socket")]
	[DataRow(0x00000000u, false, DisplayName = "no tag")]
	public void IsNameSurrogateTag_ClassifiesTheTagByItsSurrogateBit(uint tag, bool expected) =>
		Assert.AreEqual(expected, FileSystemLinkProbe.IsNameSurrogateTag(tag));

	[TestMethod]
	public void IsLink_ForAJunctionWhoseNameEndsInADotOrASpace_IsTrue()
	{
		if (!OperatingSystem.IsWindows())
			Assert.Inconclusive("Only Windows has a junction, and drops the dots and spaces that end a name.");

		using var folder = new LinkedFolder();

		string target = folder.CreateFolder("target");
		string root = folder.CreateFolder("root");

		folder.CreateFolder("root", "y");

		var junctions = new List<(string Name, string Extended)>();

		// The names that the full path of Win32 changes: a trailing dot, a trailing space, only dots, and a dot after the name of a folder.
		foreach (string name in new[] { "x.", "s ", "...", "y." })
			junctions.Add((name, folder.CreateJunctionNamed(root, name, target)));

		foreach ((string name, string extended) in junctions)
		{
			FileAttributes attributes = File.GetAttributes(extended);

			Assert.IsTrue(FileSystemLinkProbe.IsLink(extended, attributes), $"The extended path of '{name}'.");
			Assert.IsTrue(FileSystemLinkProbe.IsLink(Path.Combine(root, name), attributes), $"The plain path of '{name}'.");
		}

		// The ordinary folder that the name 'y.' reads as is no link, so a lookup of the wrong name would show.
		Assert.IsFalse(FileSystemLinkProbe.IsLink(Path.Combine(root, "y"), FileAttributes.Directory | FileAttributes.ReparsePoint));

		Assert.AreSequenceEqual(["...", "s ", "x.", "y."], ListLinks(root));
	}

	[TestMethod]
	public void IsLink_ForAJunctionWhoseNameEndsInADotBelowALongPath_IsTrue()
	{
		if (!OperatingSystem.IsWindows())
			Assert.Inconclusive("Only Windows has a junction.");

		using var folder = new LinkedFolder();

		string target = folder.CreateFolder("target");
		string deep = folder.Root;

		for (int i = 0; i < 6; i++)
			deep = Path.Combine(deep, new string((char)('a' + i), 50));

		Directory.CreateDirectory(@"\\?\" + deep);

		Assert.IsGreaterThan(260, deep.Length);

		string extended = folder.CreateJunctionNamed(deep, "z.", target);
		FileAttributes attributes = File.GetAttributes(extended);

		Assert.IsTrue(FileSystemLinkProbe.IsLink(extended, attributes));
		Assert.IsTrue(FileSystemLinkProbe.IsLink(Path.Combine(deep, "z."), attributes));
		Assert.AreSequenceEqual(["z."], ListLinks(deep));
	}

	[TestMethod]
	public void IsLink_AsARecursionPredicate_NeverWalksIntoAJunctionWhoseNameEndsInADotOrASpace()
	{
		if (!OperatingSystem.IsWindows())
			Assert.Inconclusive("Only Windows has a junction, and drops the dots and spaces that end a name.");

		using var folder = new LinkedFolder();

		string outside = folder.CreateFolder("outside");
		File.WriteAllText(Path.Combine(outside, "secret.txt"), "content");

		string root = folder.CreateFolder("root");
		File.WriteAllText(Path.Combine(root, "inside.txt"), "content");

		folder.CreateFolder("root", "y");

		foreach (string name in new[] { "x.", "s ", "y." })
			folder.CreateJunctionNamed(root, name, outside);

		string deep = root;

		for (int i = 0; i < 6; i++)
			deep = Path.Combine(deep, new string((char)('a' + i), 50));

		Directory.CreateDirectory(@"\\?\" + deep);
		File.WriteAllText(@"\\?\" + Path.Combine(deep, "deep.txt"), "content");

		folder.CreateJunctionNamed(deep, "z.", outside);

		// The walk of the file snapshot: files that are no link, and no recursion into a link.
		var options = new EnumerationOptions { AttributesToSkip = 0, RecurseSubdirectories = true };

		string[] files =
		[
			.. new FileSystemEnumerable<string>(root, static (ref FileSystemEntry entry) => entry.FileName.ToString(), options)
			{
				ShouldIncludePredicate = static (ref FileSystemEntry entry) => !entry.IsDirectory && !FileSystemLinkProbe.IsLink(ref entry),
				ShouldRecursePredicate = static (ref FileSystemEntry entry) => !FileSystemLinkProbe.IsLink(ref entry),
			}.Order(StringComparer.Ordinal),
		];

		Assert.AreSequenceEqual(["deep.txt", "inside.txt"], files);
	}

	[TestMethod]
	public void IsLink_ForADevicePath_IsTrue()
	{
		if (!OperatingSystem.IsWindows())
			Assert.Inconclusive("Only Windows has device paths.");

		Assert.IsTrue(FileSystemLinkProbe.IsLink(@"\\.\nul", FileAttributes.ReparsePoint));
		Assert.IsTrue(FileSystemLinkProbe.IsLink(@"\\?\GLOBALROOT\Device\Null", FileAttributes.ReparsePoint));
		Assert.IsTrue(FileSystemLinkProbe.IsLink(@"\??\C:\Windows", FileAttributes.ReparsePoint));
	}

	[TestMethod]
	public void IsLink_ForAPatternAndAMissingName_IsTrue()
	{
		if (!OperatingSystem.IsWindows())
			Assert.Inconclusive("Only Windows lists names as patterns.");

		using var folder = new LinkedFolder();

		string target = folder.CreateFolder("target");
		string junction = folder.CreateJunction(folder.PathOf("junction"), target);

		FileAttributes folderLink = FileAttributes.Directory | FileAttributes.ReparsePoint;

		// A pattern would match the junction, and no entry is named so.
		Assert.IsTrue(FileSystemLinkProbe.IsLink(Path.Combine(folder.Root, "junc*"), folderLink));
		Assert.IsTrue(FileSystemLinkProbe.IsLink(Path.Combine(folder.Root, "junction?"), folderLink));

		// A caller found an entry under the spelling it passes, so a name that the listing cannot find is no proof of an ordinary entry.
		Assert.IsTrue(FileSystemLinkProbe.IsLink(Path.Combine(folder.Root, "missing"), folderLink));
		Assert.IsTrue(FileSystemLinkProbe.IsLink(Path.Combine(folder.Root, "missing", "below"), folderLink));
		Assert.IsTrue(FileSystemLinkProbe.IsLink(junction, folderLink));
	}

	[TestMethod]
	public void IsLink_ForTheSpellingOfAJunctionWithATrailingDotOrSpace_IsTrue()
	{
		if (!OperatingSystem.IsWindows())
			Assert.Inconclusive("Only Windows has a junction, and reads a trailing dot or space as no part of a name.");

		using var folder = new LinkedFolder();

		string target = folder.CreateFolder("target");
		string root = folder.CreateFolder("root");
		string junction = folder.CreateJunction(Path.Combine(root, "J"), target);

		foreach (string spelling in new[] { "J.", "J ", "J..", "J. " })
		{
			string path = Path.Combine(root, spelling);

			// Win32 reads the spelling as the junction, so the attributes are the junction's, and so is the folder that a caller lists.
			FileAttributes attributes = File.GetAttributes(path);

			Assert.IsTrue((attributes & FileAttributes.ReparsePoint) != 0, $"'{spelling}' reads as the junction.");
			Assert.IsTrue(FileSystemLinkProbe.IsLink(path, attributes), $"'{spelling}' is a link.");
		}

		Assert.IsTrue(FileSystemLinkProbe.IsLink(junction, File.GetAttributes(junction)));
	}

	[TestMethod]
	public void IsLink_ForAnOrdinaryFolderWhoseNameHoldsALoneSurrogate_IsFalse()
	{
		if (!OperatingSystem.IsWindows())
			Assert.Inconclusive("Only Windows lists the name from a directory listing buffer.");

		using var folder = new LinkedFolder();

		string name = "lone\uD800x";
		string path = Path.Combine(folder.Root, name);

		try
		{
			Directory.CreateDirectory(path);
		}
		catch (Exception exception) when (exception is IOException or ArgumentException or NotSupportedException)
		{
			Assert.Inconclusive($"The file system holds no name with a lone surrogate: {exception.Message}");
		}

		// The folder is no reparse point, so the attributes are forced to make the probe read the name that the listing answers with.
		Assert.IsFalse(FileSystemLinkProbe.IsLink(path, FileAttributes.Directory | FileAttributes.ReparsePoint));
		Assert.IsEmpty(ListLinks(folder.Root));
	}

	[TestMethod]
	public void IsLink_ForAJunctionBesideAnOrdinaryFolderThatDiffersInCase_IsTrueForTheJunctionOnly()
	{
		if (!OperatingSystem.IsWindows())
			Assert.Inconclusive("Only Windows has a junction.");

		using var temp = TemporaryFolder.CreateCaseSensitive("LinkProbe_");

		string target = Directory.CreateDirectory(Path.Combine(temp.Path, "target")).FullName;
		string root = Directory.CreateDirectory(Path.Combine(temp.Path, "root")).FullName;

		Directory.CreateDirectory(Path.Combine(root, "link"));

		if (!TestLinks.TryCreateJunctionNamed(root, "Link", target, out string junction))
			Assert.Inconclusive("The session may not create a junction.");

		try
		{
			FileAttributes folderLink = FileAttributes.Directory | FileAttributes.ReparsePoint;

			Assert.IsTrue(FileSystemLinkProbe.IsLink(junction, folderLink));
			Assert.IsTrue(FileSystemLinkProbe.IsLink(Path.Combine(root, "Link"), folderLink));
			Assert.IsFalse(FileSystemLinkProbe.IsLink(Path.Combine(root, "link"), folderLink));
			Assert.AreSequenceEqual(["Link"], ListLinks(root));
		}
		finally
		{
			TestLinks.Remove(junction);
		}
	}

	[TestMethod]
	public void IsLink_WithANullPath_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => FileSystemLinkProbe.IsLink(null!, FileAttributes.ReparsePoint));
}
