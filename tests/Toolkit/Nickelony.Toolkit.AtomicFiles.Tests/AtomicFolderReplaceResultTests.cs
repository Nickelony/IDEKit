namespace Nickelony.Toolkit.AtomicFiles.Tests;

/// <summary>Covers how a replacement outcome becomes an exception for a caller that does not branch.</summary>
[TestClass]
public sealed class AtomicFolderReplaceResultTests
{
	[TestMethod]
	public void ThrowIfNotReplaced_ForAReplacedResult_ReturnsNormally() =>
		new AtomicFolderReplaceResult(AtomicFolderReplaceOutcome.Replaced).ThrowIfNotReplaced();

	[TestMethod]
	public void ThrowIfNotReplaced_ForAReplacedResultWithABackupThatStays_ReturnsNormally() =>
		new AtomicFolderReplaceResult(AtomicFolderReplaceOutcome.Replaced, new IOException("busy"), @"C:\Engine.old").ThrowIfNotReplaced();

	[TestMethod]
	public void ThrowIfNotReplaced_ForACanceledResult_ThrowsTheCancellationOfTheToken()
	{
		using var source = new CancellationTokenSource();
		source.Cancel();

		var exception = Assert.ThrowsExactly<OperationCanceledException>(() =>
			new AtomicFolderReplaceResult(AtomicFolderReplaceOutcome.Canceled).ThrowIfNotReplaced(cancellationToken: source.Token)
		);

		Assert.AreEqual(source.Token, exception.CancellationToken);
	}

	[TestMethod]
	[DataRow(AtomicFolderReplaceOutcome.Failed)]
	[DataRow(AtomicFolderReplaceOutcome.RolledBack)]
	public void ThrowIfNotReplaced_ForAnIOException_RethrowsItUnchanged(AtomicFolderReplaceOutcome outcome)
	{
		var cause = new DirectoryNotFoundException("gone");

		var exception = Assert.ThrowsExactly<DirectoryNotFoundException>(() =>
			new AtomicFolderReplaceResult(outcome, cause).ThrowIfNotReplaced(@"C:\Engine")
		);

		Assert.AreSame(cause, exception);
	}

	[TestMethod]
	[DataRow(AtomicFolderReplaceOutcome.Failed)]
	[DataRow(AtomicFolderReplaceOutcome.RolledBack)]
	public void ThrowIfNotReplaced_ForARefusedAccess_RethrowsTheUnauthorizedAccess(AtomicFolderReplaceOutcome outcome)
	{
		var cause = new UnauthorizedAccessException("denied");

		var exception = Assert.ThrowsExactly<UnauthorizedAccessException>(() => new AtomicFolderReplaceResult(outcome, cause).ThrowIfNotReplaced());

		Assert.AreSame(cause, exception);
	}

	[TestMethod]
	public void ThrowIfNotReplaced_ForAFailureWithAnotherException_WrapsItInAnIOExceptionThatNamesTheOutcome()
	{
		var cause = new PlatformNotSupportedException("no");

		var exception = Assert.ThrowsExactly<IOException>(() =>
			new AtomicFolderReplaceResult(AtomicFolderReplaceOutcome.Failed, cause).ThrowIfNotReplaced(@"C:\Engine")
		);

		Assert.AreSame(cause, exception.InnerException);

		StringAssert.Contains(exception.Message, @"C:\Engine");
		StringAssert.Contains(exception.Message, nameof(AtomicFolderReplaceOutcome.Failed));
	}

	[TestMethod]
	public void ThrowIfNotReplaced_ForAFailureWithoutAnException_ThrowsAnIOExceptionThatNamesTheOutcome()
	{
		var exception = Assert.ThrowsExactly<IOException>(() =>
			new AtomicFolderReplaceResult(AtomicFolderReplaceOutcome.RolledBack).ThrowIfNotReplaced()
		);

		Assert.IsNull(exception.InnerException);
		StringAssert.Contains(exception.Message, nameof(AtomicFolderReplaceOutcome.RolledBack));
	}

	[TestMethod]
	public void ThrowIfNotReplaced_ForAnUnknownOutcome_ThrowsAnIOExceptionThatNamesIt()
	{
		var exception = Assert.ThrowsExactly<IOException>(() =>
			new AtomicFolderReplaceResult(AtomicFolderReplaceOutcome.Unknown).ThrowIfNotReplaced()
		);

		StringAssert.Contains(exception.Message, nameof(AtomicFolderReplaceOutcome.Unknown));
	}

	[TestMethod]
	public void ThrowIfNotReplaced_ForARollbackThatFailed_NamesTheBackupFolderAndKeepsBothCauses()
	{
		var cause = new AggregateException(new IOException("move in"), new IOException("put back"));

		var exception = Assert.ThrowsExactly<IOException>(() =>
			new AtomicFolderReplaceResult(AtomicFolderReplaceOutcome.RollbackFailed, cause, @"C:\.Engine.old").ThrowIfNotReplaced(@"C:\Engine")
		);

		Assert.AreSame(cause, exception.InnerException);

		StringAssert.Contains(exception.Message, @"C:\.Engine.old");
		StringAssert.Contains(exception.Message, @"C:\Engine");
		StringAssert.Contains(exception.Message, "does not exist");
	}

	[TestMethod]
	public void ThrowIfNotReplaced_ForARollbackThatFailedWithAnIOException_StillNamesTheBackupFolder()
	{
		var cause = new IOException("put back");

		var exception = Assert.ThrowsExactly<IOException>(() =>
			new AtomicFolderReplaceResult(AtomicFolderReplaceOutcome.RollbackFailed, cause, @"C:\.Engine.old").ThrowIfNotReplaced()
		);

		Assert.AreNotSame(cause, exception);
		Assert.AreSame(cause, exception.InnerException);

		StringAssert.Contains(exception.Message, @"C:\.Engine.old");
	}
}
