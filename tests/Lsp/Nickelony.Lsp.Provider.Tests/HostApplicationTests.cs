namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class HostApplicationTests
{
	[TestMethod]
	public void Constructor_KeepsTheNameAndTheVersion()
	{
		var info = new HostApplication("Tomb Editor", "2.0");

		Assert.AreEqual("Tomb Editor", info.Name);
		Assert.AreEqual("2.0", info.Version);
		Assert.IsNull(new HostApplication("Tomb Editor").Version);
	}

	[TestMethod]
	public void Constructor_NullName_ThrowsArgumentNullException() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new HostApplication(null!));

	[TestMethod]
	[DataRow("")]
	[DataRow("   ")]
	public void Constructor_BlankName_ThrowsArgumentException(string name) =>
		Assert.ThrowsExactly<ArgumentException>(() => new HostApplication(name));
}
