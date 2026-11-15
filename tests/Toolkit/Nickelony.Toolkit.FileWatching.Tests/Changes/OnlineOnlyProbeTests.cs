namespace Nickelony.Toolkit.FileWatching.Tests;

[TestClass]
public sealed class OnlineOnlyProbeTests
{
	[TestMethod]
	[DataRow(0x00040000)]
	[DataRow(0x00400000)]
	[DataRow((int)FileAttributes.Offline)]
	[DataRow(0x00500020)]
	public void IsOnlineOnly_ForTheAttributesOfAFileThatTheProviderKeepsOnline_IsTrue(int attributes) =>
		Assert.IsTrue(OnlineOnlyProbe.IsOnlineOnly((FileAttributes)attributes));

	[TestMethod]
	[DataRow((int)FileAttributes.Normal)]
	[DataRow((int)FileAttributes.Archive)]
	[DataRow((int)(FileAttributes.Archive | FileAttributes.ReparsePoint))]
	[DataRow(0x00080020)]
	public void IsOnlineOnly_ForAnOrdinaryFileAndAPlaceholderThatIsOnTheMachine_IsFalse(int attributes) =>
		Assert.IsFalse(OnlineOnlyProbe.IsOnlineOnly((FileAttributes)attributes));
}
