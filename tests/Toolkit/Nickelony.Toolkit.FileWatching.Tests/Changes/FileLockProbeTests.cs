namespace Nickelony.Toolkit.FileWatching.Tests;

[TestClass]
public sealed class FileLockProbeTests
{
	// The attribute values that a cloud provider sets on a file that is online only, which the FileAttributes enum does not name.
	private const FileAttributes RecallOnOpen = (FileAttributes)0x00040000;
	private const FileAttributes RecallOnDataAccess = (FileAttributes)0x00400000;

	private static string CreateFile(TemporaryDirectory folder)
	{
		string path = Path.Combine(folder.Path, "file.txt");
		File.WriteAllText(path, "content");

		return path;
	}

	[TestMethod]
	public void IsLocked_ForAFileNothingHolds_IsFalse()
	{
		using var folder = new TemporaryDirectory("FileLockProbe_");
		Assert.IsFalse(FileLockProbe.IsLocked(CreateFile(folder)));
	}

	[TestMethod]
	public void IsLocked_ForAMissingFile_IsFalse()
	{
		using var folder = new TemporaryDirectory("FileLockProbe_");
		Assert.IsFalse(FileLockProbe.IsLocked(Path.Combine(folder.Path, "missing.txt")));
	}

	[TestMethod]
	public void IsLocked_ForADirectory_IsFalse()
	{
		using var folder = new TemporaryDirectory("FileLockProbe_");
		Assert.IsFalse(FileLockProbe.IsLocked(folder.Path));
	}

	[TestMethod]
	public void IsLocked_WhileAWriterAllowsReading_IsFalse()
	{
		using var folder = new TemporaryDirectory("FileLockProbe_");
		string path = CreateFile(folder);

		using var writer = new FileStream(path, mode: FileMode.Open, access: FileAccess.Write, share: FileShare.ReadWrite | FileShare.Delete);

		Assert.IsFalse(FileLockProbe.IsLocked(path));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void IsLocked_WhileAHandleHoldsTheFileWithoutSharing_IsTrueUntilItCloses()
	{
		using var folder = new TemporaryDirectory("FileLockProbe_");
		string path = CreateFile(folder);

		var held = new FileStream(path, mode: FileMode.Open, access: FileAccess.ReadWrite, share: FileShare.None);

		try
		{
			Assert.IsTrue(FileLockProbe.IsLocked(path));
		}
		finally
		{
			held.Dispose();
		}

		Assert.IsFalse(FileLockProbe.IsLocked(path));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[DataRow((int)RecallOnOpen)]
	[DataRow((int)RecallOnDataAccess)]
	[DataRow((int)FileAttributes.Offline)]
	public void IsLocked_ForAFileThatIsOnlineOnly_DoesNotOpenIt(int attributes)
	{
		using var folder = new TemporaryDirectory("FileLockProbe_");
		string path = CreateFile(folder);

		// A file that is held without sharing answers true when the probe opens it, so false shows that the probe never opened it.
		using var held = new FileStream(path, mode: FileMode.Open, access: FileAccess.ReadWrite, share: FileShare.None);

		Assert.IsFalse(FileLockProbe.IsLocked(path, _ => (FileAttributes)attributes | FileAttributes.Archive));
	}
}
