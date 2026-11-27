namespace Nickelony.Toolkit.AtomicFiles.Tests;

/// <summary>Covers the translation of a write outcome into the exception a caller that does not branch on outcomes wants.</summary>
[TestClass]
public sealed class AtomicWriteResultTests
{
	[TestMethod]
	public void ThrowIfNotWritten_ForAWrittenResult_ReturnsNormally() => new AtomicWriteResult(AtomicWriteOutcome.Written).ThrowIfNotWritten();

	[TestMethod]
	public void ThrowIfNotWritten_ForACanceledResult_ThrowsTheCancellationOfTheToken()
	{
		using var source = new CancellationTokenSource();
		source.Cancel();

		var exception = Assert.ThrowsExactly<OperationCanceledException>(() =>
			new AtomicWriteResult(AtomicWriteOutcome.Canceled).ThrowIfNotWritten(cancellationToken: source.Token)
		);

		Assert.AreEqual(source.Token, exception.CancellationToken);
	}

	[TestMethod]
	public void ThrowIfNotWritten_ForAFailureWithAnIOException_RethrowsItUnchanged()
	{
		var cause = new FileNotFoundException("gone", "x.txt");

		var exception = Assert.ThrowsExactly<FileNotFoundException>(() =>
			new AtomicWriteResult(AtomicWriteOutcome.Failed, cause).ThrowIfNotWritten("x.txt")
		);

		Assert.AreSame(cause, exception);
	}

	[TestMethod]
	public void ThrowIfNotWritten_ForARefusedAccess_RethrowsTheUnauthorizedAccess()
	{
		var cause = new UnauthorizedAccessException("denied");

		var exception = Assert.ThrowsExactly<UnauthorizedAccessException>(() =>
			new AtomicWriteResult(AtomicWriteOutcome.Failed, cause).ThrowIfNotWritten()
		);

		Assert.AreSame(cause, exception);
	}

	[TestMethod]
	public void ThrowIfNotWritten_ForARejectedWrite_ThrowsAnIOExceptionThatNamesThePath()
	{
		var exception = Assert.ThrowsExactly<IOException>(() =>
			new AtomicWriteResult(AtomicWriteOutcome.Rejected).ThrowIfNotWritten(@"C:\Maps\level.map")
		);

		StringAssert.Contains(exception.Message, @"C:\Maps\level.map");
		StringAssert.Contains(exception.Message, "precondition");
	}

	[TestMethod]
	public void ThrowIfNotWritten_ForAnUnknownPublishWithAStagedFile_NamesTheOnlyCopy()
	{
		var cause = new AggregateException(new IOException("replace"), new IOException("move"));

		var exception = Assert.ThrowsExactly<IOException>(() =>
			new AtomicWriteResult(AtomicWriteOutcome.PublishStateUnknown, cause, @"C:\Maps\.abc.tmp").ThrowIfNotWritten()
		);

		StringAssert.Contains(exception.Message, @"C:\Maps\.abc.tmp");
		Assert.AreSame(cause, exception.InnerException);
	}

	[TestMethod]
	public void ThrowIfNotWritten_ForAnUnknownPublishWithoutAStagedFile_AsksTheCallerToReadTheFile()
	{
		var exception = Assert.ThrowsExactly<IOException>(() =>
			new AtomicWriteResult(AtomicWriteOutcome.PublishStateUnknown, new IOException("boom")).ThrowIfNotWritten()
		);

		StringAssert.Contains(exception.Message, "read it");
	}

	[TestMethod]
	public void ThrowIfNotWritten_ForAFailureWithAnotherException_WrapsItInAnIOException()
	{
		var cause = new PlatformNotSupportedException("no");

		var exception = Assert.ThrowsExactly<IOException>(() => new AtomicWriteResult(AtomicWriteOutcome.Failed, cause).ThrowIfNotWritten());

		Assert.AreSame(cause, exception.InnerException);
	}
}
