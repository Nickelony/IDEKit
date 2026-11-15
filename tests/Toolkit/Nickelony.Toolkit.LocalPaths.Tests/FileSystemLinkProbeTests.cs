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
		using var folder = new TemporaryDirectory("LinkProbe_");

		string file = Path.Combine(folder.Path, "file.txt");
		File.WriteAllText(file, "content");

		Assert.IsFalse(FileSystemLinkProbe.IsLink(file, File.GetAttributes(file)));
		Assert.IsFalse(FileSystemLinkProbe.IsLink(folder.Path, File.GetAttributes(folder.Path)));
	}

	[TestMethod]
	public void IsLink_ForAnEntryWithTheReparsePointAttributeAndNoLinkTarget_IsFalse()
	{
		using var folder = new TemporaryDirectory("LinkProbe_");

		string file = Path.Combine(folder.Path, "file.txt");
		File.WriteAllText(file, "content");

		// A cloud-sync placeholder carries the attribute and has no link target, which an ordinary file stands in for here.
		Assert.IsFalse(FileSystemLinkProbe.IsLink(file, FileAttributes.Archive | FileAttributes.ReparsePoint));
		Assert.IsFalse(FileSystemLinkProbe.IsLink(folder.Path, FileAttributes.Directory | FileAttributes.ReparsePoint));
	}

	[TestMethod]
	public void IsLink_ForAFolderLink_IsTrue()
	{
		using var folder = new TemporaryDirectory("LinkProbe_");

		string target = Path.Combine(folder.Path, "target");
		string link = Path.Combine(folder.Path, "link");

		Directory.CreateDirectory(target);

		if (!TestLinks.TryCreateFolderLink(link, target))
			Assert.Inconclusive("The session may create neither a symbolic link nor a junction.");

		Assert.IsTrue(FileSystemLinkProbe.IsLink(link, File.GetAttributes(link)));
		Assert.IsFalse(FileSystemLinkProbe.IsLink(target, File.GetAttributes(target)));
	}

	[TestMethod]
	public void IsLink_ForAFileLink_IsTrue()
	{
		using var folder = new TemporaryDirectory("LinkProbe_");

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
		using var folder = new TemporaryDirectory("LinkProbe_");

		string target = Path.Combine(folder.Path, "target");
		Directory.CreateDirectory(target);

		File.WriteAllText(Path.Combine(folder.Path, "file.txt"), "content");

		if (!TestLinks.TryCreateFolderLink(Path.Combine(folder.Path, "folder-link"), target))
			Assert.Inconclusive("The session may create neither a symbolic link nor a junction.");

		bool hasFileLink = TestLinks.TryCreateFileLink(Path.Combine(folder.Path, "file-link.txt"), Path.Combine(folder.Path, "file.txt"));

		Assert.AreSequenceEqual(hasFileLink ? ["file-link.txt", "folder-link"] : ["folder-link"], ListLinks(folder.Path));
	}

	[TestMethod]
	public void IsLink_WithANullPath_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => FileSystemLinkProbe.IsLink(null!, FileAttributes.ReparsePoint));
}
