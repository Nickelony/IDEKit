using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.QuickPick.Tests;

/// <summary>
/// Covers the guards of an open-tab descriptor, the object a host attaches to it, and the key of its unsaved icon.
/// </summary>
[TestClass]
public sealed class OpenTabDescriptorTests
{
	private static readonly DocumentUri s_main = DocumentUri.FromLocalPath(Path.Combine(Path.GetTempPath(), "work", "main.ext"));

	[TestMethod]
	public void Constructor_KeepsTheTitleTheDocumentUriAndTheUnsavedFlag()
	{
		var tab = new OpenTabDescriptor("main.ext", s_main, isUnsaved: true);

		Assert.AreEqual("main.ext", tab.Title);
		Assert.AreSame(s_main, tab.DocumentUri);
		Assert.IsTrue(tab.IsUnsaved);
	}

	[TestMethod]
	public void Constructor_ANullTitle_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new OpenTabDescriptor(null!, s_main, isUnsaved: false));

	[TestMethod]
	public void Constructor_ANullDocumentUri_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new OpenTabDescriptor("main.ext", null!, isUnsaved: false));

	[TestMethod]
	public void Constructor_AnEmptyTitle_IsAccepted_AndADocumentWithoutAFileKeepsItsUri()
	{
		var untitled = DocumentUri.Untitled("Untitled-1");
		var tab = new OpenTabDescriptor(string.Empty, untitled, isUnsaved: false);

		Assert.AreEqual(string.Empty, tab.Title);
		Assert.AreSame(untitled, tab.DocumentUri);
		Assert.IsNull(tab.DocumentUri.LocalPath);
	}

	[TestMethod]
	public void Tag_IsNullByDefault_AndKeepsTheObjectTheHostAttaches()
	{
		object host = new();

		Assert.IsNull(new OpenTabDescriptor("main.ext", s_main, isUnsaved: false).Tag);
		Assert.AreSame(host, new OpenTabDescriptor("main.ext", s_main, isUnsaved: false) { Tag = host }.Tag);
	}

	[TestMethod]
	public void TwoTabsOfOneDocument_ShareTheDocumentUri_AndDifferInTheTag()
	{
		var first = new OpenTabDescriptor("main.ext", s_main, isUnsaved: false) { Tag = "left" };
		var second = new OpenTabDescriptor("main.ext", s_main, isUnsaved: false) { Tag = "right" };

		Assert.AreSame(first.DocumentUri, second.DocumentUri);
		Assert.AreNotEqual(first, second);
	}

	[TestMethod]
	public void UnsavedIconKey_IsTheKeyAHostMapsToTheMarkOfAnUnsavedTab() => Assert.AreEqual("unsaved", OpenTabDescriptor.UnsavedIconKey);
}
