namespace Nickelony.Toolkit.AtomicFiles.Tests;

/// <summary>Covers the defaults and the validation of the write options and of the file operations that the writer publishes with.</summary>
[TestClass]
public sealed class AtomicWriteOptionsTests
{
	[TestMethod]
	public void Default_ReplacesOrCreatesWithNoPrecondition()
	{
		Assert.AreEqual(AtomicWriteMode.ReplaceOrCreate, AtomicWriteOptions.Default.Mode);
		Assert.IsNull(AtomicWriteOptions.Default.Precondition);
	}

	[TestMethod]
	public void Mode_OutsideTheEnum_Throws()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new AtomicWriteOptions { Mode = (AtomicWriteMode)99 });
	}

	[TestMethod]
	public void Primitives_Default_ActOnTheLocalFileSystem()
	{
		using var temp = new TemporaryDirectory();
		string staged = temp.GetFilePath("staged.txt");
		string destination = temp.GetFilePath("destination.txt");
		File.WriteAllText(staged, "new");
		File.WriteAllText(destination, "old");

		AtomicFilePrimitives.Default.Replace(staged, destination);

		Assert.AreEqual("new", File.ReadAllText(destination));
		Assert.IsFalse(File.Exists(staged));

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
		Action<string, string> replace = static (_, _) => { };

		var primitives = new AtomicFilePrimitives { Replace = replace };

		Assert.AreSame(replace, primitives.Replace);
		Assert.AreSame(AtomicFilePrimitives.Default.MoveFile, primitives.MoveFile);
		Assert.AreSame(AtomicFilePrimitives.Default.DeleteFile, primitives.DeleteFile);
	}

	[TestMethod]
	public void Primitives_WithANullOperation_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new AtomicFilePrimitives { Replace = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => new AtomicFilePrimitives { MoveFile = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => new AtomicFilePrimitives { DeleteFile = null! });
	}
}
