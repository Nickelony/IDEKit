namespace Nickelony.Toolkit.LocalPaths.Tests;

/// <summary>Covers the test that follows links before the comparer applies the case rule of the volume.</summary>
[TestClass]
public sealed class LocalPathFinalPathComparerTests
{
	private static readonly DocumentUriComparer s_comparer = new DocumentIdentityPolicy().Comparer;

	[TestMethod]
	public void IsFolderOrDescendantThroughLinks_OfAFileInsideTheFolder_IsTrue()
	{
		using var folder = new LinkedFolder();

		string inside = folder.CreateFolder("inside");
		string file = folder.CreateFile("inside", "a.txt");

		Assert.IsTrue(LocalPath.IsFolderOrDescendantThroughLinks(file, inside, s_comparer));
		Assert.IsTrue(LocalPath.IsFolderOrDescendantThroughLinks(Path.Combine(inside, "not-yet.txt"), inside, s_comparer));
	}

	[TestMethod]
	public void IsFolderOrDescendantThroughLinks_OfALinkInsideThatLeadsOutside_IsFalse()
	{
		using var folder = new LinkedFolder();

		string inside = folder.CreateFolder("inside");
		string secret = folder.CreateFile("outside", "secret.txt");
		string link = folder.CreateFileLink(Path.Combine(inside, "innocent.txt"), secret);

		Assert.IsTrue(s_comparer.IsFolderOrDescendant(link, inside), "The text of the path says it is inside.");
		Assert.IsFalse(LocalPath.IsFolderOrDescendantThroughLinks(link, inside, s_comparer));
	}

	[TestMethod]
	public void IsFolderOrDescendantThroughLinks_WhenTheFolderIsItselfALink_HoldsItsFiles()
	{
		using var folder = new LinkedFolder();

		string real = folder.CreateFolder("real");
		folder.CreateFile("real", "a.txt");
		string alias = folder.CreateFolderLink(folder.PathOf("alias"), real);

		Assert.IsTrue(LocalPath.IsFolderOrDescendantThroughLinks(Path.Combine(alias, "a.txt"), alias, s_comparer));
		Assert.IsTrue(LocalPath.IsFolderOrDescendantThroughLinks(Path.Combine(real, "a.txt"), alias, s_comparer));
	}

	[TestMethod]
	public void IsFolderOrDescendantThroughLinks_OfALinkThatCannotBeFollowed_IsFalse()
	{
		using var folder = new LinkedFolder();

		string inside = folder.CreateFolder("inside");
		string dangling = folder.CreateFileLink(Path.Combine(inside, "dangling.txt"), folder.PathOf("missing.txt"));

		Assert.IsFalse(LocalPath.IsFolderOrDescendantThroughLinks(dangling, inside, s_comparer));
	}

	[TestMethod]
	public void IsFolderOrDescendantThroughLinks_OfARelativePath_IsFalse()
	{
		using var folder = new LinkedFolder();

		Assert.IsFalse(LocalPath.IsFolderOrDescendantThroughLinks("relative.txt", folder.Root, s_comparer));
	}

	[TestMethod]
	public void IsFolderOrDescendantThroughLinks_OfANullPathOrFolder_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => LocalPath.IsFolderOrDescendantThroughLinks(null!, "folder", s_comparer));
		Assert.ThrowsExactly<ArgumentNullException>(() => LocalPath.IsFolderOrDescendantThroughLinks("path", null!, s_comparer));
	}

	[TestMethod]
	public void IsFolderOrDescendantThroughLinks_OfANullComparer_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => LocalPath.IsFolderOrDescendantThroughLinks("path", "folder", (DocumentUriComparer)null!));
}
