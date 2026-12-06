using System.Text;

namespace Nickelony.Toolkit.AtomicFiles.Tests;

/// <summary>Covers the lock file: one holder, who holds it, the file going away with the handle, and a folder that refuses the file.</summary>
[TestClass]
public sealed class ExclusiveFileLockTests
{
	[TestMethod]
	public void Acquire_OfAFreeLock_HoldsItAndWritesTheHolder()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("state/project.lock");

		ExclusiveFileLockResult result = ExclusiveFileLock.Acquire(path, "{\"pid\":1}"u8);

		Assert.AreEqual(ExclusiveFileLockOutcome.Acquired, result.Outcome);
		Assert.IsNotNull(result.Lock);
		Assert.AreEqual(Path.GetFullPath(path), result.Lock.FilePath);
		Assert.IsTrue(File.Exists(path), "The folder of the lock file is created.");

		result.Lock.Dispose();
	}

	[TestMethod]
	public void Acquire_WhileHeld_ReportsTheHolderToTheContender()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("project.lock");

		using ExclusiveFileLock held = ExclusiveFileLock.Acquire(path, "holder-one"u8).Lock!;
		ExclusiveFileLockResult second = ExclusiveFileLock.Acquire(path, "holder-two"u8);

		Assert.AreEqual(ExclusiveFileLockOutcome.HeldByOther, second.Outcome);
		Assert.IsNull(second.Lock);

		// The exclusive advisory lock of a Unix-like system refuses the read of the contender as well.
		if (OperatingSystem.IsWindows())
			Assert.AreEqual("holder-one", Encoding.UTF8.GetString(second.HolderData!.Value.Span));
		else
			Assert.IsNull(second.HolderData);
	}

	[TestMethod]
	public void Acquire_WhileHeldByAHolderThatWroteNoData_ReportsNoHolderDataAndNotAnEmptyValue()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("project.lock");

		using ExclusiveFileLock held = ExclusiveFileLock.Acquire(path).Lock!;
		ExclusiveFileLockResult second = ExclusiveFileLock.Acquire(path, "holder-two"u8);

		Assert.AreEqual(ExclusiveFileLockOutcome.HeldByOther, second.Outcome);
		Assert.IsNull(second.HolderData);
	}

	[TestMethod]
	public void Acquire_WhileHeld_LeavesTheLockFileToItsHolder()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("project.lock");

		using ExclusiveFileLock held = ExclusiveFileLock.Acquire(path, "holder-one"u8).Lock!;

		_ = ExclusiveFileLock.Acquire(path, "holder-two"u8);
		ExclusiveFileLockResult third = ExclusiveFileLock.Acquire(path, "holder-three"u8);

		Assert.AreEqual(ExclusiveFileLockOutcome.HeldByOther, third.Outcome, "A refused contender neither deletes nor takes the lock file.");
		Assert.IsTrue(File.Exists(path));
	}

	[TestMethod]
	public void Dispose_RemovesTheFile_AndTheLockCanBeTakenAgain()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("project.lock");

		ExclusiveFileLock.Acquire(path).Lock!.Dispose();

		Assert.IsFalse(File.Exists(path));

		ExclusiveFileLockResult again = ExclusiveFileLock.Acquire(path);

		Assert.AreEqual(ExclusiveFileLockOutcome.Acquired, again.Outcome);
		again.Lock!.Dispose();
	}

	[TestMethod]
	public void Dispose_Twice_DoesNotThrow()
	{
		using var temp = new TemporaryFolder();
		ExclusiveFileLock held = ExclusiveFileLock.Acquire(temp.GetFilePath("project.lock")).Lock!;

		held.Dispose();
		held.Dispose();
	}

	[TestMethod]
	public void Acquire_OfAPathWhoseFolderIsAFile_IsUnavailableWithTheError()
	{
		using var temp = new TemporaryFolder();
		string blocker = temp.GetFilePath("blocker");
		File.WriteAllText(blocker, "x");

		ExclusiveFileLockResult result = ExclusiveFileLock.Acquire(Path.Combine(blocker, "project.lock"));

		Assert.AreEqual(ExclusiveFileLockOutcome.Unavailable, result.Outcome);
		Assert.IsNotNull(result.Exception);
	}

	[TestMethod]
	public void Acquire_OfABlankPath_Throws() => Assert.ThrowsExactly<ArgumentException>(() => ExclusiveFileLock.Acquire(" "));
}
