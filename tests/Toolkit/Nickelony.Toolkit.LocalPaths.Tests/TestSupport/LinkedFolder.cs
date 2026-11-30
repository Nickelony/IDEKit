namespace Nickelony.Toolkit.LocalPaths.Tests;

/// <summary>
/// A temporary folder in which a test builds a tree of files, folders and links, and which removes every link
/// before the folder goes.
/// </summary>
/// <remarks>
/// A method that creates a link ends the test as inconclusive when the session may not create that kind of link,
/// so a test never fails for a missing privilege.
/// </remarks>
internal sealed class LinkedFolder : IDisposable
{
	private readonly TemporaryFolder _folder = new("FinalPath_");
	private readonly List<string> _links = [];

	/// <summary>The folder, spelled as <see cref="Path.GetTempPath"/> spells it.</summary>
	public string Root => _folder.Path;

	/// <summary>The path that the operating system finally reaches for <see cref="Root"/>, so an expectation holds on any machine.</summary>
	public string FinalRoot
	{
		get
		{
			Assert.IsTrue(LocalPath.TryGetFinalPath(Root, out string finalRoot), "The temporary folder has a final path.");
			return finalRoot;
		}
	}

	/// <summary>Returns the path of an entry below the folder.</summary>
	public string PathOf(params string[] segments) => System.IO.Path.Combine([Root, .. segments]);

	/// <summary>Creates a folder, and the folders above it, below the folder.</summary>
	public string CreateFolder(params string[] segments)
	{
		string path = PathOf(segments);

		Directory.CreateDirectory(path);

		return path;
	}

	/// <summary>Creates a file below the folder.</summary>
	public string CreateFile(params string[] segments)
	{
		string path = PathOf(segments);

		Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
		File.WriteAllText(path, "content");

		return path;
	}

	/// <summary>Creates a symbolic link to a file, which need not exist.</summary>
	public string CreateFileLink(string link, string target)
	{
		if (!TestLinks.TryCreateFileLink(link, target))
			Assert.Inconclusive("The session may not create a symbolic link.");

		_links.Add(link);

		return link;
	}

	/// <summary>Creates a symbolic link to a folder, which need not exist.</summary>
	public string CreateFolderSymbolicLink(string link, string target)
	{
		if (!TestLinks.TryCreateFolderSymbolicLink(link, target))
			Assert.Inconclusive("The session may not create a symbolic link.");

		_links.Add(link);

		return link;
	}

	/// <summary>Creates a link to a folder: a symbolic link, or on Windows a junction where the session may not create one.</summary>
	public string CreateFolderLink(string link, string target)
	{
		if (!TestLinks.TryCreateFolderLink(link, target))
			Assert.Inconclusive("The session may create neither a symbolic link nor a junction.");

		_links.Add(link);

		return link;
	}

	/// <summary>Creates a junction to a folder, which exists.</summary>
	public string CreateJunction(string link, string target)
	{
		if (!TestLinks.TryCreateJunction(link, target))
			Assert.Inconclusive("The session may not create a junction.");

		_links.Add(link);

		return link;
	}

	/// <summary>Creates a junction under a name that a shell would change, such as one with a trailing dot or space.</summary>
	/// <param name="folder">The full path of the folder that holds the junction.</param>
	/// <param name="name">The name of the junction.</param>
	/// <param name="target">The full path of the folder that the junction names.</param>
	/// <returns>The path of the junction in the extended-length form, which names the entry exactly.</returns>
	public string CreateJunctionNamed(string folder, string name, string target)
	{
		if (!TestLinks.TryCreateJunctionNamed(folder, name, target, out string link))
			Assert.Inconclusive("The session may not create a junction.");

		_links.Add(link);

		return link;
	}

	/// <summary>Removes every link of the folder, the last one first, and then the folder.</summary>
	public void Dispose()
	{
		for (int i = _links.Count - 1; i >= 0; i--)
			TestLinks.Remove(_links[i]);

		_folder.Dispose();
	}
}
