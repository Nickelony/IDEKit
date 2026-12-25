namespace Nickelony.Toolkit.LocalPaths.Tests;

[TestClass]
public sealed class HeldItemProbeTests
{
	[TestMethod]
	public void FindHeldItem_OfAnItemThatNobodyHolds_ReturnsNullAndChangesNothing()
	{
		using var folder = new LinkedFolder();

		string parent = folder.CreateFolder("folder");
		folder.CreateFile("folder", "sub", "a.txt");

		Assert.IsNull(HeldItemProbe.FindHeldItem(parent));
		Assert.IsNull(HeldItemProbe.FindHeldItem(folder.PathOf("folder", "sub", "a.txt")));
		Assert.IsNull(HeldItemProbe.FindHeldItem(folder.PathOf("missing.txt")));
		Assert.IsTrue(File.Exists(folder.PathOf("folder", "sub", "a.txt")));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void FindHeldItem_OnWindows_NamesTheFileThatAProgramKeepsOpen()
	{
		using var folder = new LinkedFolder();

		string parent = folder.CreateFolder("folder");
		folder.CreateFile("folder", "sub", "a.txt");
		string file = folder.PathOf("folder", "sub", "a.txt");

		using (new FileStream(file, mode: FileMode.Open, access: FileAccess.Read, share: FileShare.ReadWrite))
		{
			Assert.AreEqual(file, HeldItemProbe.FindHeldItem(file));
			Assert.AreEqual(file, HeldItemProbe.FindHeldItem(parent));
		}

		using (new FileStream(file, mode: FileMode.Open, access: FileAccess.Read, share: FileShare.ReadWrite | FileShare.Delete))
			Assert.IsNull(HeldItemProbe.FindHeldItem(file), "The program lets a delete happen.");

		Assert.IsNull(HeldItemProbe.FindHeldItem(parent));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	public void FindHeldItem_OnUnix_NamesAnItemOfAFolderThatTheProcessMayNotChange()
	{
		if (OperatingSystem.IsWindows())
			return;

		if (Environment.IsPrivilegedProcess)
			Assert.Inconclusive("A privileged process may change every folder.");

		using var folder = new LinkedFolder();

		string parent = folder.CreateFolder("folder");
		folder.CreateFile("folder", "a.txt");
		string file = folder.PathOf("folder", "a.txt");

		File.SetUnixFileMode(parent, UnixFileMode.UserRead | UnixFileMode.UserExecute);

		try
		{
			Assert.AreEqual(file, HeldItemProbe.FindHeldItem(file));
			Assert.AreEqual(folder.PathOf("folder", "new.txt"), HeldItemProbe.FindHeldItem(folder.PathOf("folder", "new.txt")));
			Assert.IsNull(HeldItemProbe.FindHeldItem(parent), "The folder can move with what it holds.");
		}
		finally
		{
			File.SetUnixFileMode(parent, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
		}
	}
}
