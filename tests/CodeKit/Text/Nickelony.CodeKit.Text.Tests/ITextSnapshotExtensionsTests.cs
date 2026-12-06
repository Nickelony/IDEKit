namespace Nickelony.CodeKit.Text.Tests;

[TestClass]
public sealed class ITextSnapshotExtensionsTests
{
	[TestMethod]
	public void GetText_ReturnsTheWholeText()
	{
		const string Text = "one\r\ntwo\n";

		ITextSnapshot snapshot = new StringTextSnapshot(Text);

		Assert.AreEqual(Text, snapshot.GetText());
		Assert.AreEqual(snapshot.GetText(0, snapshot.TextLength), snapshot.GetText());
	}

	[TestMethod]
	public void GetText_OfAnEmptySnapshot_IsEmpty() => Assert.AreEqual(string.Empty, new StringTextSnapshot(string.Empty).GetText());

	[TestMethod]
	public void GetText_OfAStringBackedSnapshot_ReturnsTheBackingInstance()
	{
		string text = new('a', 100);

		Assert.AreSame(text, new StringTextSnapshot(text).GetText());
	}

	[TestMethod]
	public void GetText_ANullSnapshot_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => ITextSnapshotExtensions.GetText(null!));
}
