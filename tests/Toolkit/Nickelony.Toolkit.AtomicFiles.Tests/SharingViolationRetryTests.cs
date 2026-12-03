namespace Nickelony.Toolkit.AtomicFiles.Tests;

/// <summary>
/// Covers the retry of a replace, a move, a delete or an open directly: which failures it repeats, how often,
/// and what it checks between attempts.
/// </summary>
[TestClass]
public sealed class SharingViolationRetryTests
{
	private const int SharingViolation = unchecked((int)0x80070020);
	private const int LockViolation = unchecked((int)0x80070021);
	private const int UnableToRemoveReplaced = unchecked((int)0x80070497);
	private const int UnableToMoveReplacement = unchecked((int)0x80070498);
	private const int UnableToMoveReplacement2 = unchecked((int)0x80070499);
	private const int GenericIOFailure = unchecked((int)0x80131620);

	public required TestContext TestContext { get; set; }

	[TestMethod]
	[DataRow(SharingViolation, true)]
	[DataRow(LockViolation, true)]
	[DataRow(UnableToRemoveReplaced, true)]
	[DataRow(UnableToMoveReplacement, false)]
	[DataRow(UnableToMoveReplacement2, false)]
	[DataRow(GenericIOFailure, false)]
	public void IsSharingViolation_FollowsTheHResultOfTheFailure(int hResult, bool expected) =>
		Assert.AreEqual(expected, SharingViolationRetry.IsSharingViolation(new IOException("The file is in use.", hResult)));

	[TestMethod]
	public void IsSharingViolation_OfNull_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => SharingViolationRetry.IsSharingViolation(null!));

	[TestMethod]
	public async Task RunAsync_AnOperationThatFailsOnce_RunsAgainAndReturnsNull()
	{
		int calls = 0;

		string? rejected = await SharingViolationRetry.RunAsync<string>(
			() =>
			{
				if (++calls == 1)
					throw new IOException("The file is in use.", SharingViolation);
			},

			checkPreconditionAsync: null,
			TestContext.CancellationToken
		);

		Assert.IsNull(rejected);
		Assert.AreEqual(2, calls);
	}

	[TestMethod]
	public async Task RunAsync_WithoutAPrecondition_RunsAgainAfterASharingViolation()
	{
		int calls = 0;

		await SharingViolationRetry.RunAsync(
			() =>
			{
				if (++calls == 1)
					throw new IOException("The file is in use.", SharingViolation);
			},

			TestContext.CancellationToken
		);

		Assert.AreEqual(2, calls);
	}

	[TestMethod]
	public async Task RunAsync_AnOperationThatKeepsFailing_RunsOnceMoreThanItHasDelaysAndThrowsTheLastFailure()
	{
		int calls = 0;

		IOException exception = await Assert.ThrowsExactlyAsync<IOException>(() =>
			SharingViolationRetry.RunAsync<string>(
				() =>
				{
					calls++;
					throw new IOException($"Attempt {calls}.", LockViolation);
				},

				checkPreconditionAsync: null,
				TestContext.CancellationToken
			)
		);

		Assert.AreEqual(5, calls);
		Assert.AreEqual("Attempt 5.", exception.Message);
	}

	[TestMethod]
	public async Task RunAsync_AFailureThatIsNotTransient_RunsOnce()
	{
		int calls = 0;

		await Assert.ThrowsExactlyAsync<IOException>(() =>
			SharingViolationRetry.RunAsync(
				() =>
				{
					calls++;
					throw new IOException("The replacement was removed.", UnableToMoveReplacement);
				},

				TestContext.CancellationToken
			)
		);

		Assert.AreEqual(1, calls);
	}

	[TestMethod]
	public async Task RunAsync_ChecksThePreconditionBeforeEachRetry()
	{
		int calls = 0;
		int checks = 0;

		await Assert.ThrowsExactlyAsync<IOException>(() =>
			SharingViolationRetry.RunAsync(
				() =>
				{
					calls++;
					throw new IOException("The file is in use.", SharingViolation);
				},

				_ =>
				{
					checks++;
					return Task.FromResult<string?>(null);
				},

				TestContext.CancellationToken
			)
		);

		Assert.AreEqual(5, calls);
		Assert.AreEqual(4, checks);
	}

	[TestMethod]
	public async Task RunAsync_ADecliningPrecondition_EndsTheRetryWithItsAnswer()
	{
		int calls = 0;

		string? rejected = await SharingViolationRetry.RunAsync(
			() =>
			{
				calls++;
				throw new IOException("The file is in use.", SharingViolation);
			},

			_ => Task.FromResult<string?>("changed meanwhile"),
			TestContext.CancellationToken
		);

		Assert.AreEqual("changed meanwhile", rejected);
		Assert.AreEqual(1, calls);
	}

	[TestMethod]
	public async Task RunAsync_ATokenCanceledDuringTheDelay_StopsTheRetry()
	{
		using CancellationTokenSource cancellation = new();
		int calls = 0;

		await Assert.ThrowsAsync<OperationCanceledException>(() =>
			SharingViolationRetry.RunAsync(
				() =>
				{
					calls++;
					cancellation.Cancel();

					throw new IOException("The file is in use.", SharingViolation);
				},

				cancellation.Token
			)
		);

		Assert.AreEqual(1, calls);
	}

	[TestMethod]
	public async Task RunAsync_OfANullOperation_Throws()
	{
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => SharingViolationRetry.RunAsync(null!, TestContext.CancellationToken));

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() =>
			SharingViolationRetry.RunAsync<string>(null!, checkPreconditionAsync: null, TestContext.CancellationToken)
		);
	}
}
