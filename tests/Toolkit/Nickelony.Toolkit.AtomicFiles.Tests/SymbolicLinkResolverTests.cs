namespace Nickelony.Toolkit.AtomicFiles.Tests;

/// <summary>
/// Covers which path the resolver names for a file, a missing path, a link, a dangling link and a link loop.
/// </summary>
[TestClass]
public sealed class SymbolicLinkResolverTests
{
	[TestMethod]
	public void Resolve_OfAFileThatIsNotALink_ReturnsThePathUnchanged()
	{
		using var temp = new TemporaryDirectory();

		string path = temp.GetFilePath("file.txt");
		File.WriteAllText(path, "content");

		Assert.AreEqual(path, SymbolicLinkResolver.Resolve(path));
	}

	[TestMethod]
	public void Resolve_OfAPathThatDoesNotExist_ReturnsThePathUnchanged()
	{
		using var temp = new TemporaryDirectory();

		string path = temp.GetFilePath("missing.txt");

		Assert.AreEqual(path, SymbolicLinkResolver.Resolve(path));
	}

	[TestMethod]
	public void Resolve_OfARelativePathThatIsNotALink_ReturnsItUnchanged()
	{
		const string path = "relative-path-that-does-not-exist.txt";
		Assert.AreEqual(path, SymbolicLinkResolver.Resolve(path));
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("   ")]
	public void Resolve_OfAnEmptyPath_Throws(string path) => Assert.ThrowsExactly<ArgumentException>(() => SymbolicLinkResolver.Resolve(path));

	[TestMethod]
	public void Resolve_OfANullPath_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => SymbolicLinkResolver.Resolve(null!));

	[TestMethod]
	public void Resolve_OfALink_ReturnsTheFullPathOfTheTarget()
	{
		using var temp = new TemporaryDirectory();

		string target = temp.GetFilePath("target.txt");
		string link = temp.GetFilePath("link.txt");

		File.WriteAllText(target, "content");
		CreateFileLinkOrSkip(link, target);

		Assert.AreEqual(target, SymbolicLinkResolver.Resolve(link));
	}

	[TestMethod]
	public void Resolve_OfAChainOfLinks_ReturnsTheFinalTarget()
	{
		using var temp = new TemporaryDirectory();

		string target = temp.GetFilePath("target.txt");
		string middle = temp.GetFilePath("middle.txt");
		string link = temp.GetFilePath("link.txt");

		File.WriteAllText(target, "content");

		CreateFileLinkOrSkip(middle, target);
		CreateFileLinkOrSkip(link, middle);

		Assert.AreEqual(target, SymbolicLinkResolver.Resolve(link));
	}

	[TestMethod]
	public void Resolve_OfALinkWithARelativeTarget_ReturnsTheFullPathOfTheTarget()
	{
		using var temp = new TemporaryDirectory();

		string linkDirectory = Directory.CreateDirectory(temp.GetFilePath("here")).FullName;
		string targetDirectory = Directory.CreateDirectory(temp.GetFilePath("elsewhere")).FullName;
		string target = Path.Combine(targetDirectory, "target.txt");

		File.WriteAllText(target, "content");
		CreateFileLinkOrSkip(Path.Combine(linkDirectory, "link.txt"), Path.Combine("..", "elsewhere", "target.txt"));

		Assert.AreEqual(target, SymbolicLinkResolver.Resolve(Path.Combine(linkDirectory, "link.txt")));
	}

	[TestMethod]
	public void Resolve_OfADanglingLink_ReturnsThePathOfTheMissingTarget()
	{
		using var temp = new TemporaryDirectory();

		string target = temp.GetFilePath("missing.txt");
		string link = temp.GetFilePath("link.txt");

		CreateFileLinkOrSkip(link, target);

		Assert.AreEqual(target, SymbolicLinkResolver.Resolve(link));
		Assert.IsFalse(File.Exists(target));
	}

	[TestMethod]
	public void Resolve_OfALinkLoop_ThrowsIOException()
	{
		using var temp = new TemporaryDirectory();

		string first = temp.GetFilePath("first.txt");
		string second = temp.GetFilePath("second.txt");

		CreateFileLinkOrSkip(first, second);
		CreateFileLinkOrSkip(second, first);

		Assert.ThrowsExactly<IOException>(() => SymbolicLinkResolver.Resolve(first));
	}

	private static void CreateFileLinkOrSkip(string link, string target)
	{
		try
		{
			File.CreateSymbolicLink(link, target);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
		{
			Assert.Inconclusive($"The session may not create a symbolic link: {exception.Message}");
		}
	}
}
