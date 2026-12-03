namespace Nickelony.Toolkit.AtomicFiles.Tests;

/// <summary>
/// Covers the defaults and the validation of the write options and of the file operations that the writer
/// publishes with.
/// </summary>
[TestClass]
public sealed class AtomicWriteOptionsTests
{
	[TestMethod]
	public void Default_ReplacesOrCreatesWithNoPrecondition()
	{
		Assert.AreEqual(AtomicWriteMode.ReplaceOrCreate, AtomicWriteOptions.Default.Mode);
		Assert.IsNull(AtomicWriteOptions.Default.CheckPreconditionAsync);
	}

	[TestMethod]
	public void Mode_OutsideTheEnum_Throws() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new AtomicWriteOptions { Mode = (AtomicWriteMode)99 });

	[TestMethod]
	public void Primitives_Default_ActOnTheLocalFileSystem()
	{
		using var temp = new TemporaryFolder();

		string staged = temp.GetFilePath("staged.txt");
		string destination = temp.GetFilePath("destination.txt");
		string backup = temp.GetFilePath("backup.txt");

		File.WriteAllText(staged, "new");
		File.WriteAllText(destination, "old");

		AtomicFilePrimitives.Default.ReplaceFile(staged, destination, backup);

		Assert.AreEqual("new", File.ReadAllText(destination));
		Assert.IsFalse(File.Exists(staged));

		// The replaced file stays at the backup path where the platform keeps it until the replace ends, and nowhere else.
		Assert.AreEqual(OperatingSystem.IsWindows(), File.Exists(backup));

		File.WriteAllText(staged, "again");
		Assert.ThrowsExactly<IOException>(() => AtomicFilePrimitives.Default.MoveFile(staged, destination));

		AtomicFilePrimitives.Default.DeleteFile(staged);
		AtomicFilePrimitives.Default.DeleteFile(staged);

		Assert.IsFalse(File.Exists(staged));
		Assert.AreEqual("new", File.ReadAllText(destination));
	}

	[TestMethod]
	public void Primitives_WithOneSubstitute_KeepsTheOtherDefaults()
	{
		var primitives = new AtomicFilePrimitives { ReplaceFile = ReplaceNothing };

		Assert.AreSame(ReplaceNothing, primitives.ReplaceFile);
		Assert.AreSame(AtomicFilePrimitives.Default.MoveFile, primitives.MoveFile);
		Assert.AreSame(AtomicFilePrimitives.Default.DeleteFile, primitives.DeleteFile);
		Assert.AreSame(AtomicFilePrimitives.Default.FileExists, primitives.FileExists);
	}

	[TestMethod]
	public void Primitives_WithANullOperation_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new AtomicFilePrimitives { FileExists = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => new AtomicFilePrimitives { ReplaceFile = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => new AtomicFilePrimitives { MoveFile = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => new AtomicFilePrimitives { DeleteFile = null! });
	}

	[TestMethod]
	public void Primitives_DefaultFileExists_IsTrueForAFileOnly()
	{
		using var temp = new TemporaryFolder();
		string file = temp.GetFilePath("file.txt");
		File.WriteAllText(file, "content");

		Assert.IsTrue(AtomicFilePrimitives.Default.FileExists(file));
		Assert.IsFalse(AtomicFilePrimitives.Default.FileExists(temp.GetFilePath("missing.txt")));
		Assert.IsFalse(AtomicFilePrimitives.Default.FileExists(temp.Path));
	}

	private static void ReplaceNothing(string _1, string _2, string _3) { }
}
