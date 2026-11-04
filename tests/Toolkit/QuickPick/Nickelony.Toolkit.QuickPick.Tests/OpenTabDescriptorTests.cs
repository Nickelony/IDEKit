namespace Nickelony.Toolkit.QuickPick.Tests;

/// <summary>Covers the guards of an open-tab descriptor, the object a host attaches to it, and the key of its unsaved icon.</summary>
[TestClass]
public sealed class OpenTabDescriptorTests
{
	[TestMethod]
	public void Constructor_KeepsTheTitleTheDocumentIdAndTheUnsavedFlag()
	{
		var tab = new OpenTabDescriptor("main.ext", "C:/work/main.ext", isUnsaved: true);

		Assert.AreEqual("main.ext", tab.Title);
		Assert.AreEqual("C:/work/main.ext", tab.DocumentId);
		Assert.IsTrue(tab.IsUnsaved);
	}

	[TestMethod]
	public void Constructor_ANullTitle_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new OpenTabDescriptor(null!, "C:/work/main.ext", isUnsaved: false));

	[TestMethod]
	public void Constructor_ANullDocumentId_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new OpenTabDescriptor("main.ext", null!, isUnsaved: false));

	[TestMethod]
	public void Constructor_AnEmptyTitleAndAnEmptyDocumentId_AreAccepted()
	{
		var tab = new OpenTabDescriptor(string.Empty, string.Empty, isUnsaved: false);

		Assert.AreEqual(string.Empty, tab.Title);
		Assert.AreEqual(string.Empty, tab.DocumentId);
	}

	[TestMethod]
	public void Tag_IsNullByDefault_AndKeepsTheObjectTheHostAttaches()
	{
		var host = new object();

		Assert.IsNull(new OpenTabDescriptor("main.ext", "C:/work/main.ext", isUnsaved: false).Tag);
		Assert.AreSame(host, new OpenTabDescriptor("main.ext", "C:/work/main.ext", isUnsaved: false) { Tag = host }.Tag);
	}

	[TestMethod]
	public void TwoTabsOfOneDocument_ShareTheDocumentId_AndDifferInTheTag()
	{
		var first = new OpenTabDescriptor("main.ext", "C:/work/main.ext", isUnsaved: false) { Tag = "left" };
		var second = new OpenTabDescriptor("main.ext", "C:/work/main.ext", isUnsaved: false) { Tag = "right" };

		Assert.AreEqual(first.DocumentId, second.DocumentId);
		Assert.AreNotEqual(first, second);
	}

	[TestMethod]
	public void UnsavedIconKey_IsTheKeyAHostMapsToTheMarkOfAnUnsavedTab() => Assert.AreEqual("unsaved", OpenTabDescriptor.UnsavedIconKey);
}
