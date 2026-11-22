namespace Nickelony.Toolkit.DragAndDrop.Tests;

[TestClass]
public sealed class DragOptionsTests
{
	[TestMethod]
	public void ItemCountFormat_WithTheNameOfTheCount_IsKept() =>
		Assert.AreEqual("{0} Dateien", (DragOptions.Default with { ItemCountFormat = "{0} Dateien" }).ItemCountFormat);

	[TestMethod]
	public void ItemCountFormat_WithNoCountAtAll_IsKept() =>
		Assert.AreEqual("Mehrere Dateien", (DragOptions.Default with { ItemCountFormat = "Mehrere Dateien" }).ItemCountFormat);

	[TestMethod]
	public void ItemCountFormat_NamingAnArgumentTheCallDoesNotSupply_IsRefused()
	{
		ArgumentException refusal = Assert.ThrowsExactly<ArgumentException>(() => DragOptions.Default with { ItemCountFormat = "{1} Dateien" });

		Assert.AreEqual(nameof(DragOptions.ItemCountFormat), refusal.ParamName);
	}

	[TestMethod]
	public void ItemCountFormat_ThatIsNoCompositeFormat_IsRefused() =>
		Assert.ThrowsExactly<ArgumentException>(() => DragOptions.Default with { ItemCountFormat = "{0 Dateien" });

	[TestMethod]
	public void ItemCountFormat_AssignedNull_IsRefused() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => DragOptions.Default with { ItemCountFormat = null! });
}
