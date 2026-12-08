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
	public void ThrowIfNotWritten_ForARejectedWrite_ThrowsATypedExceptionThatNamesThePath()
	{
		var exception = Assert.ThrowsExactly<AtomicWriteException>(() =>
			new AtomicWriteResult(AtomicWriteOutcome.Rejected).ThrowIfNotWritten(@"C:\Maps\level.map")
		);

		Assert.AreEqual(AtomicWriteOutcome.Rejected, exception.Outcome);
		Assert.AreEqual(@"C:\Maps\level.map", exception.DestinationPath);
		Assert.IsNull(exception.StagedFilePath);
		StringAssert.Contains(exception.Message, @"C:\Maps\level.map");
		StringAssert.Contains(exception.Message, "precondition");
	}

	[TestMethod]
	public void ThrowIfNotWritten_ForAnUnknownPublish_ThrowsATypedExceptionWithTheOutcomeAndBothPaths()
	{
		var cause = new AggregateException(new IOException("replace"), new IOException("move"));

		var exception = Assert.ThrowsExactly<AtomicWriteException>(() =>
			new AtomicWriteResult(AtomicWriteOutcome.PublishStateUnknown, cause, @"C:\Maps\.abc.tmp").ThrowIfNotWritten(@"C:\Maps\level.map")
		);

		Assert.AreEqual(AtomicWriteOutcome.PublishStateUnknown, exception.Outcome);
		Assert.AreEqual(@"C:\Maps\level.map", exception.DestinationPath);
		Assert.AreEqual(@"C:\Maps\.abc.tmp", exception.StagedFilePath);
		Assert.AreSame(cause, exception.InnerException);
	}

	[TestMethod]
	public void ThrowIfNotWritten_ForAnUnknownPublish_ThrowsAnExceptionThatAnIOExceptionHandlerCatches()
	{
		var result = new AtomicWriteResult(AtomicWriteOutcome.PublishStateUnknown, new IOException("boom"));

		var exception = Assert.Throws<IOException>(() => result.ThrowIfNotWritten());

		Assert.IsInstanceOfType<AtomicWriteException>(exception);
	}

	[TestMethod]
	public void ThrowIfNotWritten_ForAnUnknownPublishWithAPathAndAStagedFile_NamesBoth()
	{
		var exception = Assert.ThrowsExactly<AtomicWriteException>(() =>
			new AtomicWriteResult(AtomicWriteOutcome.PublishStateUnknown, new IOException("boom"), @"C:\Maps\.abc.tmp").ThrowIfNotWritten(
				@"C:\Maps\level.map"
			)
		);

		Assert.AreEqual(
			@"The file 'C:\Maps\level.map' could not be replaced, and it may hold its old content or the new. The new content is also in 'C:\Maps\.abc.tmp'.",
			exception.Message
		);
	}

	[TestMethod]
	public void ThrowIfNotWritten_ForAnUnknownPublishWithAPathAndNoStagedFile_NamesOnlyThePath()
	{
		var exception = Assert.ThrowsExactly<AtomicWriteException>(() =>
			new AtomicWriteResult(AtomicWriteOutcome.PublishStateUnknown, new IOException("boom")).ThrowIfNotWritten(@"C:\Engine	omb4.exe")
		);

		Assert.AreEqual(
			@"The file 'C:\Engine	omb4.exe' could not be replaced, and it may hold its old content or the new.",
			exception.Message
		);
	}

	[TestMethod]
	public void ThrowIfNotWritten_ForAnUnknownPublishWithNoPathAndAStagedFile_NamesOnlyTheStagedFile()
	{
		var exception = Assert.ThrowsExactly<AtomicWriteException>(() =>
			new AtomicWriteResult(AtomicWriteOutcome.PublishStateUnknown, new IOException("boom"), @"C:\Maps\.abc.tmp").ThrowIfNotWritten()
		);

		Assert.IsNull(exception.DestinationPath);
		Assert.AreEqual(
			@"The file could not be replaced, and it may hold its old content or the new. The new content is also in 'C:\Maps\.abc.tmp'.",
			exception.Message
		);
	}

	[TestMethod]
	public void ThrowIfNotWritten_ForAnUnknownPublishWithNeitherPathNorStagedFile_GivesNoAdviceToReadTheFile()
	{
		var exception = Assert.ThrowsExactly<AtomicWriteException>(() =>
			new AtomicWriteResult(AtomicWriteOutcome.PublishStateUnknown, new IOException("boom")).ThrowIfNotWritten()
		);

		Assert.IsNull(exception.DestinationPath);
		Assert.IsNull(exception.StagedFilePath);
		Assert.AreEqual("The file could not be replaced, and it may hold its old content or the new.", exception.Message);
	}

	[TestMethod]
	public void ThrowIfNotWritten_ForAFailureWithAnotherException_WrapsItInATypedException()
	{
		var cause = new PlatformNotSupportedException("no");

		var exception = Assert.ThrowsExactly<AtomicWriteException>(() =>
			new AtomicWriteResult(AtomicWriteOutcome.Failed, cause).ThrowIfNotWritten("x.txt")
		);

		Assert.AreEqual(AtomicWriteOutcome.Failed, exception.Outcome);
		Assert.AreEqual("x.txt", exception.DestinationPath);
		Assert.IsNull(exception.StagedFilePath);
		Assert.AreSame(cause, exception.InnerException);
	}
}
