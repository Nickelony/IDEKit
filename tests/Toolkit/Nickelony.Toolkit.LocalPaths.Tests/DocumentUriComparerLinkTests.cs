namespace Nickelony.Toolkit.LocalPaths.Tests;

/// <summary>Covers the test of the comparer that follows links before it applies the case rule of the volume.</summary>
[TestClass]
public sealed class DocumentUriComparerLinkTests
{
	private static readonly DocumentUriComparer s_comparer = new DocumentIdentityPolicy().Comparer;

	[TestMethod]
	public void IsFolderOrDescendantThroughLinks_OfAFileInsideTheFolder_IsTrue()
	{
		using var folder = new LinkedFolder();

		string inside = folder.CreateFolder("inside");
		string file = folder.CreateFile("inside", "a.txt");

		Assert.IsTrue(s_comparer.IsFolderOrDescendantThroughLinks(file, inside));
		Assert.IsTrue(s_comparer.IsFolderOrDescendantThroughLinks(Path.Combine(inside, "not-yet.txt"), inside));
	}

	[TestMethod]
	public void IsFolderOrDescendantThroughLinks_OfALinkInsideThatLeadsOutside_IsFalse()
	{
		using var folder = new LinkedFolder();

		string inside = folder.CreateFolder("inside");
		string secret = folder.CreateFile("outside", "secret.txt");
		string link = folder.CreateFileLink(Path.Combine(inside, "innocent.txt"), secret);

		Assert.IsTrue(s_comparer.IsFolderOrDescendant(link, inside), "The text of the path says it is inside.");
		Assert.IsFalse(s_comparer.IsFolderOrDescendantThroughLinks(link, inside));
	}

	[TestMethod]
	public void IsFolderOrDescendantThroughLinks_WhenTheFolderIsItselfALink_HoldsItsFiles()
	{
		using var folder = new LinkedFolder();

		string real = folder.CreateFolder("real");
		folder.CreateFile("real", "a.txt");
		string alias = folder.CreateFolderLink(folder.PathOf("alias"), real);

		Assert.IsTrue(s_comparer.IsFolderOrDescendantThroughLinks(Path.Combine(alias, "a.txt"), alias));
		Assert.IsTrue(s_comparer.IsFolderOrDescendantThroughLinks(Path.Combine(real, "a.txt"), alias));
	}

	[TestMethod]
	public void IsFolderOrDescendantThroughLinks_OfALinkThatCannotBeFollowed_IsFalse()
	{
		using var folder = new LinkedFolder();

		string inside = folder.CreateFolder("inside");
		string dangling = folder.CreateFileLink(Path.Combine(inside, "dangling.txt"), folder.PathOf("missing.txt"));

		Assert.IsFalse(s_comparer.IsFolderOrDescendantThroughLinks(dangling, inside));
	}

	[TestMethod]
	public void IsFolderOrDescendantThroughLinks_OfARelativePath_IsFalse()
	{
		using var folder = new LinkedFolder();

		Assert.IsFalse(s_comparer.IsFolderOrDescendantThroughLinks("relative.txt", folder.Root));
	}

	[TestMethod]
	public void IsFolderOrDescendantThroughLinks_OfANullPathOrFolder_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => s_comparer.IsFolderOrDescendantThroughLinks(null!, "folder"));
		Assert.ThrowsExactly<ArgumentNullException>(() => s_comparer.IsFolderOrDescendantThroughLinks("path", null!));
	}
}
