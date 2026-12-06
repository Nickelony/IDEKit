namespace Nickelony.CodeKit.Documents.Tests;

/// <summary>Covers the bounded wait that repeats a store call while an operation holds the document.</summary>
[TestClass]
public sealed class DocumentOperationRetryTests
{
	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task WhileInProgressAsync_AResultThatIsNotRefused_RunsTheCallOnce()
	{
		int calls = 0;

		DocumentSaveOutcome result = await DocumentOperationRetry.WhileInProgressAsync(
			_ =>
			{
				calls++;
				return Task.FromResult(DocumentSaveOutcome.Saved);
			},

			outcome => outcome == DocumentSaveOutcome.OperationInProgress,
			delay: TimeSpan.Zero,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveOutcome.Saved, result);
		Assert.AreEqual(1, calls);
	}

	[TestMethod]
	public async Task WhileInProgressAsync_ARefusalThatEnds_ReturnsTheFirstResultThatIsNotRefused()
	{
		var outcomes = new Queue<DocumentSaveOutcome>(
			[DocumentSaveOutcome.OperationInProgress, DocumentSaveOutcome.OperationInProgress, DocumentSaveOutcome.Saved]
		);

		int calls = 0;

		DocumentSaveOutcome result = await DocumentOperationRetry.WhileInProgressAsync(
			_ =>
			{
				calls++;
				return Task.FromResult(outcomes.Dequeue());
			},

			outcome => outcome == DocumentSaveOutcome.OperationInProgress,
			delay: TimeSpan.Zero,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveOutcome.Saved, result);
		Assert.AreEqual(3, calls);
	}

	[TestMethod]
	public async Task WhileInProgressAsync_ARefusalThatNeverEnds_StopsAfterTheAttemptsAndReturnsTheLastRefusal()
	{
		int calls = 0;

		DocumentSaveOutcome result = await DocumentOperationRetry.WhileInProgressAsync(
			_ =>
			{
				calls++;
				return Task.FromResult(DocumentSaveOutcome.OperationInProgress);
			},

			outcome => outcome == DocumentSaveOutcome.OperationInProgress,
			attempts: 4,
			delay: TimeSpan.Zero,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveOutcome.OperationInProgress, result);
		Assert.AreEqual(4, calls);
	}

	[TestMethod]
	public async Task WhileInProgressAsync_ACallThatThrows_PropagatesAtOnceWithoutAnotherAttempt()
	{
		int calls = 0;

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(
			() => DocumentOperationRetry.WhileInProgressAsync<DocumentSaveOutcome>(
				_ =>
				{
					calls++;
					throw new InvalidOperationException("The store failed.");
				},

				_ => true,
				delay: TimeSpan.Zero,
				cancellationToken: TestContext.CancellationToken
			)
		);

		Assert.AreEqual(1, calls);
	}

	[TestMethod]
	public async Task WhileInProgressAsync_ATokenCanceledDuringTheDelay_CallsTheOperationOnceMoreAndReturnsItsCanceledResult()
	{
		using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);

		int calls = 0;

		DocumentSaveOutcome result = await DocumentOperationRetry.WhileInProgressAsync(
			token =>
			{
				calls++;

				// The first call runs before the cancel and meets the refusal; the call after the cancel reports it as the store does.
				if (token.IsCancellationRequested)
					return Task.FromResult(DocumentSaveOutcome.Canceled);

				cancellation.Cancel();

				return Task.FromResult(DocumentSaveOutcome.OperationInProgress);
			},

			outcome => outcome == DocumentSaveOutcome.OperationInProgress,
			delay: TimeSpan.FromMinutes(1),
			cancellationToken: cancellation.Token
		);

		Assert.AreEqual(DocumentSaveOutcome.Canceled, result);
		Assert.AreEqual(2, calls);
	}

	[TestMethod]
	public async Task WhileInProgressAsync_AnOperationThatThrowsForACanceledToken_StillThrowsFromTheLastCall()
	{
		using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);

		await Assert.ThrowsAsync<OperationCanceledException>(
			() => DocumentOperationRetry.WhileInProgressAsync(
				token =>
				{
					token.ThrowIfCancellationRequested();
					cancellation.Cancel();

					return Task.FromResult(DocumentSaveOutcome.OperationInProgress);
				},

				outcome => outcome == DocumentSaveOutcome.OperationInProgress,
				delay: TimeSpan.FromMinutes(1),
				cancellationToken: cancellation.Token
			)
		);
	}

	[TestMethod]
	public async Task WhileInProgressAsync_TheToken_ReachesTheCall()
	{
		CancellationToken received = default;

		await DocumentOperationRetry.WhileInProgressAsync(
			token =>
			{
				received = token;
				return Task.FromResult(DocumentSaveOutcome.Saved);
			},

			_ => false,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(TestContext.CancellationToken, received);
	}

	[TestMethod]
	public async Task WhileInProgressAsync_InvalidArguments_Throw()
	{
		Func<CancellationToken, Task<int>> operation = _ => Task.FromResult(0);

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => DocumentOperationRetry.WhileInProgressAsync<int>(null!, _ => false));
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => DocumentOperationRetry.WhileInProgressAsync(operation, null!));
		await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() => DocumentOperationRetry.WhileInProgressAsync(operation, _ => false, attempts: 0));

		await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(
			() => DocumentOperationRetry.WhileInProgressAsync(operation, _ => false, delay: TimeSpan.FromMilliseconds(-1))
		);

		await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(
			() => DocumentOperationRetry.WhileInProgressAsync(operation, _ => false, delay: TimeSpan.FromDays(30))
		);
	}
}
