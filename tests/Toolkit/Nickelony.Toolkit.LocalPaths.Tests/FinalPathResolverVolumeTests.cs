namespace Nickelony.Toolkit.LocalPaths.Tests;

/// <summary>
/// Covers the text rules that decide, before any call to the file system, whether a Windows path may be opened: which
/// spellings are no file, which volume a path is on, and whether that volume is the one of the folder.
/// </summary>
[TestClass]
public sealed class FinalPathResolverVolumeTests
{
	[TestMethod]
	[DataRow(@"\\localhost\pipe\name")]
	[DataRow(@"\\LOCALHOST\PIPE\name")]
	[DataRow(@"\\host\pipe")]
	[DataRow(@"\\host\IPC$")]
	[DataRow(@"\\host\ipc$\x")]
	[DataRow(@"\\host\mailslot\x")]
	[DataRow(@"\\host\DavWWWRoot\x")]
	[DataRow(@"\\host@SSL\share\x")]
	[DataRow(@"\\host@8080\share\x")]
	[DataRow(@"\\host@SSL\DavWWWRoot\x")]
	[DataRow(@"\\host@SSL")]
	[DataRow(@"\\\srv\share\x")]
	[DataRow(@"\\\\srv\share\x")]
	[DataRow(@"\\srv\\x")]
	[DataRow(@"\\srv")]
	[DataRow(@"\\srv\")]
	public void IsRefused_OfAPathThatIsNoFile_IsTrue(string path) => Assert.IsTrue(FinalPathResolver.IsRefused(path));

	[TestMethod]
	[DataRow(@"C:\work\a.txt")]
	[DataRow(@"C:\")]
	[DataRow(@"\\server\share\x")]
	[DataRow(@"\\server\data\x")]
	[DataRow(@"\\localhost\C$\x")]
	[DataRow(@"\\pipeserver\share\x")]
	[DataRow(@"\\server\share\pipe\x")]
	[DataRow(@"\\server\share\IPC$")]
	public void IsRefused_OfAPathOnAnOrdinaryVolume_IsFalse(string path) => Assert.IsFalse(FinalPathResolver.IsRefused(path));

	[TestMethod]
	[DataRow(@"C:\a\b", "C:")]
	[DataRow(@"c:\a\b", "c:")]
	[DataRow(@"D:\", "D:")]
	[DataRow(@"\\Server\Share\a\b", @"\\Server\Share")]
	[DataRow(@"\\server\share", @"\\server\share")]
	[DataRow(@"\\server", @"\\server")]
	[DataRow(@"\\\srv\share\x", @"\\\srv")]
	[DataRow(@"relative\a", "")]
	public void GetVolumeDesignator_OfAPath_NamesTheDriveOrTheServerAndShare(string path, string expected) =>
		Assert.AreEqual(expected, FinalPathResolver.GetVolumeDesignator(path));

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[DataRow(@"C:\a\x", @"C:\ws", @"C:\ws", true, "the drive of the folder")]
	[DataRow(@"c:\a\x", @"C:\ws", @"C:\ws", true, "the drive in another case")]
	[DataRow(@"D:\x", @"C:\ws", @"C:\ws", false, "another drive")]
	[DataRow(@"D:\x", @"C:\ws", @"D:\real", true, "the drive that the folder leads to")]
	[DataRow(@"\\evil\share\x", @"C:\ws", @"C:\ws", false, "a server that the folder does not name")]
	[DataRow(@"\\EVIL\share\x", @"\\srv\share\ws", @"\\srv\share\ws", false, "another server with the share of the folder")]
	[DataRow(@"\\srv\other\x", @"\\srv\share\ws", @"\\srv\share\ws", false, "another share on the server of the folder")]
	[DataRow(@"\\SRV\SHARE\x", @"\\srv\share\ws", @"\\srv\share\ws", true, "the share of the folder in another case")]
	[DataRow(@"\\srv\share\x", @"X:\ws", @"\\srv\share\ws", true, "the share that a mapped drive leads to")]
	[DataRow(@"X:\x", @"X:\ws", @"\\srv\share\ws", true, "the mapped drive as the folder is written")]
	public void MayResolve_OnWindows_OpensOnlyAPathOnTheVolumeOfTheFolder(
		string path,
		string folder,
		string finalFolder,
		bool expected,
		string reason
	) => Assert.AreEqual(expected, FinalPathResolver.MayResolve(path, folder, finalFolder), reason);

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	public void MayResolve_OnAUnixLikeSystem_IsAlwaysTrue() => Assert.IsTrue(FinalPathResolver.MayResolve("/a/x", "/b", "/c"));
}
