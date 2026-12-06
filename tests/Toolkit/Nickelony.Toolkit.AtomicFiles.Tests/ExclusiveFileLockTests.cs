using System.Text;

namespace Nickelony.Toolkit.AtomicFiles.Tests;

/// <summary>Covers the lock file: one holder, who holds it, the file going away with the handle, and a folder that refuses the file.</summary>
[TestClass]
public sealed class ExclusiveFileLockTests
{
	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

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

	[TestMethod]
	public async Task AcquireAsync_OfAFreeLock_HoldsItAndWritesTheHolder()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("state/project.lock");

		ExclusiveFileLockResult result = await ExclusiveFileLock.AcquireAsync(path, TimeSpan.Zero, "{\"pid\":1}"u8.ToArray(), Token);

		Assert.AreEqual(ExclusiveFileLockOutcome.Acquired, result.Outcome);
		Assert.IsNotNull(result.Lock);
		Assert.IsTrue(File.Exists(path));

		result.Lock.Dispose();
	}

	[TestMethod]
	public async Task AcquireAsync_WhileHeldAndTheTimeIsUp_ReportsHeldByOtherWithTheHolderAndTheLastError()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("project.lock");

		using ExclusiveFileLock held = ExclusiveFileLock.Acquire(path, "holder-one"u8).Lock!;

		ExclusiveFileLockResult result = await ExclusiveFileLock.AcquireAsync(path, TimeSpan.FromMilliseconds(250.0), "holder-two"u8.ToArray(), Token);

		Assert.AreEqual(ExclusiveFileLockOutcome.HeldByOther, result.Outcome, "A timeout is a result and not an exception.");
		Assert.IsNull(result.Lock);
		Assert.IsInstanceOfType<IOException>(result.Exception, "The last failure is attached.");

		if (OperatingSystem.IsWindows())
			Assert.AreEqual("holder-one", Encoding.UTF8.GetString(result.HolderData!.Value.Span));
	}

	[TestMethod]
	public async Task AcquireAsync_WithATimeoutOfZeroWhileHeld_TriesOnce()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("project.lock");

		using ExclusiveFileLock held = ExclusiveFileLock.Acquire(path).Lock!;

		ExclusiveFileLockResult result = await ExclusiveFileLock.AcquireAsync(path, TimeSpan.Zero, cancellationToken: Token);

		Assert.AreEqual(ExclusiveFileLockOutcome.HeldByOther, result.Outcome);
	}

	[TestMethod]
	public async Task AcquireAsync_WhenTheHolderReleasesInTime_TakesTheLock()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("project.lock");

		ExclusiveFileLock held = ExclusiveFileLock.Acquire(path, "holder-one"u8).Lock!;

		Task<ExclusiveFileLockResult> waiting = ExclusiveFileLock.AcquireAsync(path, TimeSpan.FromSeconds(30.0), "holder-two"u8.ToArray(), Token);

		await Task.Delay(250, Token);
		Assert.IsFalse(waiting.IsCompleted, "The contender waits while another holds the lock.");

		held.Dispose();

		ExclusiveFileLockResult result = await waiting;

		Assert.AreEqual(ExclusiveFileLockOutcome.Acquired, result.Outcome);

		result.Lock!.Dispose();
	}

	[TestMethod]
	public async Task AcquireAsync_WhenTheHolderReleasesWhileAnotherHandleIsOpen_WaitsOutTheDeletePendingFileAndTakesTheLock()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("project.lock");

		ExclusiveFileLock held = ExclusiveFileLock.Acquire(path, "holder-one"u8).Lock!;

		Task<ExclusiveFileLockResult> waiting = ExclusiveFileLock.AcquireAsync(path, TimeSpan.FromSeconds(30.0), "holder-two"u8.ToArray(), Token);

		await Task.Delay(150, Token);

		// The handle that a contender opens to read the holder, which keeps the released file delete-pending on Windows.
		using var reader = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

		held.Dispose();

		await Task.Delay(350, Token);
		Assert.IsFalse(waiting.IsCompleted, "The wait goes on while the released file is refused, and the time is not up.");

		reader.Dispose();

		ExclusiveFileLockResult result = await waiting;

		Assert.AreEqual(ExclusiveFileLockOutcome.Acquired, result.Outcome);

		result.Lock!.Dispose();
	}

	[TestMethod]
	public async Task AcquireAsync_WhenTheTokenIsCanceledWhileWaiting_ReportsCanceledAndDoesNotThrow()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("project.lock");

		using ExclusiveFileLock held = ExclusiveFileLock.Acquire(path).Lock!;
		using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);

		Task<ExclusiveFileLockResult> waiting = ExclusiveFileLock.AcquireAsync(path, Timeout.InfiniteTimeSpan, cancellationToken: cancellation.Token);

		await Task.Delay(150, Token);
		await cancellation.CancelAsync();

		ExclusiveFileLockResult result = await waiting;

		Assert.AreEqual(ExclusiveFileLockOutcome.Canceled, result.Outcome);
	}

	[TestMethod]
	public async Task AcquireAsync_OfATokenCanceledBeforeTheCall_ReportsCanceledWithoutTouchingTheFile()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("project.lock");

		using var canceled = new CancellationTokenSource();
		await canceled.CancelAsync();

		ExclusiveFileLockResult result = await ExclusiveFileLock.AcquireAsync(path, TimeSpan.FromSeconds(1.0), cancellationToken: canceled.Token);

		Assert.AreEqual(ExclusiveFileLockOutcome.Canceled, result.Outcome);
		Assert.IsFalse(File.Exists(path));
	}

	[TestMethod]
	public async Task AcquireAsync_OfAPathWhoseFolderIsAFile_IsUnavailableAtOnce()
	{
		using var temp = new TemporaryFolder();
		string blocker = temp.GetFilePath("blocker");
		await File.WriteAllTextAsync(blocker, "x", Token);

		ExclusiveFileLockResult result = await ExclusiveFileLock.AcquireAsync(Path.Combine(blocker, "project.lock"), TimeSpan.FromSeconds(30.0), cancellationToken: Token);

		Assert.AreEqual(ExclusiveFileLockOutcome.Unavailable, result.Outcome);
		Assert.IsNotNull(result.Exception);
	}

	[TestMethod]
	public void AcquireAsync_OfABlankPath_ThrowsBeforeTheTaskIsReturned()
		=> Assert.ThrowsExactly<ArgumentException>(() => _ = ExclusiveFileLock.AcquireAsync(" ", TimeSpan.Zero));

	[TestMethod]
	public void AcquireAsync_WithANegativeTimeout_ThrowsBeforeTheTaskIsReturned()
		=> Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = ExclusiveFileLock.AcquireAsync("project.lock", TimeSpan.FromSeconds(-1.0)));
}
