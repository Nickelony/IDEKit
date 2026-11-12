namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class HostIdentityTests
{
	[TestMethod]
	public void Constructor_KeepsTheNameAndTheVersion()
	{
		var info = new HostIdentity("Tomb Editor", "2.0");

		Assert.AreEqual("Tomb Editor", info.Name);
		Assert.AreEqual("2.0", info.Version);
		Assert.IsNull(new HostIdentity("Tomb Editor").Version);
	}

	[TestMethod]
	public void Constructor_NullName_ThrowsArgumentNullException() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new HostIdentity(null!));

	[TestMethod]
	[DataRow("")]
	[DataRow("   ")]
	public void Constructor_BlankName_ThrowsArgumentException(string name) =>
		Assert.ThrowsExactly<ArgumentException>(() => new HostIdentity(name));
}
