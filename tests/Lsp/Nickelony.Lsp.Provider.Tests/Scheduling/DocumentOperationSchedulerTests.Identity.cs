namespace Nickelony.Lsp.Provider.Tests;

public sealed partial class DocumentOperationSchedulerTests
{
	private static readonly TimeSpan s_identityTimeout = TimeSpan.FromSeconds(10);

	private static DocumentOperationScheduler CreateSchedulerFor(DocumentIdentityPolicy identity) =>
		new(LanguageServerFeatureProviderOptions.Default with { DocumentIdentity = identity });

	private static DocumentIdentityPolicy CaseInsensitiveIdentity { get; } = new() { FileDefault = LocalPathComparisonPolicy.CaseInsensitive };

	private static DocumentIdentityPolicy CaseSensitiveIdentity { get; } = new() { FileDefault = LocalPathComparisonPolicy.CaseSensitive };

	[TestMethod]
	public async Task EnqueuePerDocumentAsync_ForTwoSpellingsThatTheIdentityCallsEqual_TakesOneLane()
	{
		DocumentOperationScheduler scheduler = CreateSchedulerFor(CaseInsensitiveIdentity);

		DocumentUri lower = DocumentUri.FromLocalPath(TestPaths.Script("lane.ext"));
		DocumentUri upper = DocumentUri.FromLocalPath(TestPaths.Script("LANE.EXT"));

		var firstStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var allowFirstToFinish = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		Task<bool> first = scheduler.EnqueuePerDocumentAsync(
			lower,

			async _ =>
			{
				firstStarted.TrySetResult(true);
				await allowFirstToFinish.Task.ConfigureAwait(false);

				return true;
			},

			CancellationToken.None
		);

		await firstStarted.Task.WaitAsync(s_identityTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Task<bool> second = scheduler.EnqueuePerDocumentAsync(
			upper,

			_ =>
			{
				// One lane serializes the two spellings, so the second runs only after the first released the lane.
				Assert.IsTrue(allowFirstToFinish.Task.IsCompleted, "A spelling the identity calls equal must wait on the lane of the first.");
				return Task.FromResult(true);
			},

			CancellationToken.None
		);

		allowFirstToFinish.TrySetResult(true);

		Assert.IsTrue(await first.WaitAsync(s_identityTimeout, TestContext.CancellationToken).ConfigureAwait(false));
		Assert.IsTrue(await second.WaitAsync(s_identityTimeout, TestContext.CancellationToken).ConfigureAwait(false));
	}

	[TestMethod]
	public async Task EnqueuePerDocumentAsync_ForTwoSpellingsThatTheIdentityKeepsApart_TakesTwoLanes()
	{
		DocumentOperationScheduler scheduler = CreateSchedulerFor(CaseSensitiveIdentity);

		DocumentUri lower = DocumentUri.FromLocalPath(TestPaths.Script("lane.ext"));
		DocumentUri upper = DocumentUri.FromLocalPath(TestPaths.Script("LANE.EXT"));

		var firstStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var allowFirstToFinish = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		Task<bool> first = scheduler.EnqueuePerDocumentAsync(
			lower,

			async _ =>
			{
				firstStarted.TrySetResult(true);
				await allowFirstToFinish.Task.ConfigureAwait(false);

				return true;
			},

			CancellationToken.None
		);

		await firstStarted.Task.WaitAsync(s_identityTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		// The other document has a lane of its own, so it completes while the first still holds its lane.
		bool second = await scheduler
			.EnqueuePerDocumentAsync(upper, static _ => Task.FromResult(true), CancellationToken.None)
			.WaitAsync(s_identityTimeout, TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.IsTrue(second);
		Assert.IsFalse(first.IsCompleted);

		allowFirstToFinish.TrySetResult(true);

		Assert.IsTrue(await first.WaitAsync(s_identityTimeout, TestContext.CancellationToken).ConfigureAwait(false));
	}

	[TestMethod]
	public async Task EnqueuePerDocumentAsync_InsideADeclaredVolume_FollowsThePolicyOfTheVolume()
	{
		string volumeRoot = Path.Combine(TestPaths.Root, "Insensitive");

		var identity = new DocumentIdentityPolicy
		{
			FileDefault = LocalPathComparisonPolicy.CaseSensitive,
			Volumes = new Dictionary<string, LocalPathComparisonPolicy> { [volumeRoot] = LocalPathComparisonPolicy.CaseInsensitive },
		};

		DocumentOperationScheduler scheduler = CreateSchedulerFor(identity);

		await AssertSharesALaneAsync(scheduler, firstPath: Path.Combine(volumeRoot, "a.ext"), secondPath: Path.Combine(volumeRoot, "A.EXT"), expectedShared: true);
		await AssertSharesALaneAsync(scheduler, firstPath: TestPaths.Script("a.ext"), secondPath: TestPaths.Script("A.EXT"), expectedShared: false);
	}

	[TestMethod]
	public void ReserveCall_ForARenameInBothDirections_ClaimsTheDocumentsInOneOrder()
	{
		DocumentOperationScheduler scheduler = CreateSchedulerFor(CaseSensitiveIdentity);

		DocumentUri first = DocumentUri.FromLocalPath(TestPaths.Script("first.ext"));
		DocumentUri second = DocumentUri.FromLocalPath(TestPaths.Script("second.ext"));

		CallOrderTracker.CallReservation forward = scheduler.ReserveCall(first, second);
		CallOrderTracker.CallReservation backward = scheduler.ReserveCall(second, first);

		Assert.HasCount(2, forward.Documents);
		Assert.AreSequenceEqual([.. forward.Documents], [.. backward.Documents]);

		forward.Complete();
		backward.Complete();
	}

	[TestMethod]
	public void ReserveCall_ForSpellingsInAnyOrder_SortsThemByTheComparerThatKeysTheLanes()
	{
		DocumentIdentityPolicy identity = CaseInsensitiveIdentity;
		DocumentOperationScheduler scheduler = CreateSchedulerFor(identity);

		DocumentUri[] spellings =
		[
			DocumentUri.FromLocalPath(TestPaths.Script("a.ext")),
			DocumentUri.FromLocalPath(TestPaths.Script("A.EXT")),
			DocumentUri.FromLocalPath(TestPaths.Script("b.ext")),
			DocumentUri.FromLocalPath(TestPaths.Script("B.EXT")),
			DocumentUri.FromLocalPath(TestPaths.Script("_c.ext")),
			DocumentUri.FromLocalPath(TestPaths.Script("[d].ext")),
			DocumentUri.FromLocalPath(TestPaths.Script("z.ext")),
		];

		var reservations = new List<CallOrderTracker.CallReservation>();

		foreach (DocumentUri left in spellings)
		{
			foreach (DocumentUri right in spellings)
			{
				CallOrderTracker.CallReservation reservation = scheduler.ReserveCall(left, right);
				reservations.Add(reservation);

				DocumentUri[] claimed = reservation.Documents;

				if (identity.Comparer.Equals(left, right))
				{
					Assert.HasCount(1, claimed, "Two spellings of one document claim one lane.");
					continue;
				}

				Assert.HasCount(2, claimed);
				Assert.IsLessThan(0, identity.Comparer.Compare(claimed[0], claimed[1]), "The claimed documents follow the order of the comparer.");

				// The same pair in the other direction claims the same two documents in the same order.
				CallOrderTracker.CallReservation reversed = scheduler.ReserveCall(right, left);
				reservations.Add(reversed);

				Assert.IsTrue(identity.Comparer.Equals(claimed[0], reversed.Documents[0]));
				Assert.IsTrue(identity.Comparer.Equals(claimed[1], reversed.Documents[1]));
			}
		}

		foreach (CallOrderTracker.CallReservation reservation in reservations)
			reservation.Complete();
	}

	[TestMethod]
	public async Task EnqueueExclusivePerDocumentAsync_ForRenamesInBothDirections_NeverDeadlocksOrOverlapsOnADocument()
	{
		DocumentOperationScheduler scheduler = CreateSchedulerFor(CaseInsensitiveIdentity);

		// Each document has two spellings that the identity calls equal.
		DocumentUri[] first = [DocumentUri.FromLocalPath(TestPaths.Script("rename-a.ext")), DocumentUri.FromLocalPath(TestPaths.Script("RENAME-A.EXT"))];
		DocumentUri[] second = [DocumentUri.FromLocalPath(TestPaths.Script("rename-b.ext")), DocumentUri.FromLocalPath(TestPaths.Script("RENAME-B.EXT"))];

		var occupancy = new int[2];
		int overlaps = 0;

		async Task<bool> OccupyAsync(int document)
		{
			if (Interlocked.Increment(ref occupancy[document]) > 1)
				Interlocked.Increment(ref overlaps);

			await Task.Yield();

			Interlocked.Decrement(ref occupancy[document]);
			return true;
		}

		async Task<bool> RenameAsync(CancellationToken _)
		{
			await OccupyAsync(0).ConfigureAwait(false);
			return await OccupyAsync(1).ConfigureAwait(false);
		}

		var operations = new List<Task>();

		for (int i = 0; i < 200; i++)
		{
			DocumentUri source = first[i % 2];
			DocumentUri destination = second[(i / 2) % 2];

			// The rename runs in both directions between the two documents, in any spelling, with per-document work on each of them around it.
			operations.Add(
				i % 3 == 0
					? scheduler.EnqueueExclusivePerDocumentAsync(firstDocumentUri: destination, secondDocumentUri: source, operation: RenameAsync, cancellationToken: CancellationToken.None)
					: scheduler.EnqueueExclusivePerDocumentAsync(firstDocumentUri: source, secondDocumentUri: destination, operation: RenameAsync, cancellationToken: CancellationToken.None)
			);

			operations.Add(scheduler.EnqueuePerDocumentAsync(first[(i + 1) % 2], _ => OccupyAsync(0), CancellationToken.None));
			operations.Add(scheduler.EnqueuePerDocumentAsync(second[(i + 1) % 2], _ => OccupyAsync(1), CancellationToken.None));
		}

		await Task.WhenAll(operations).WaitAsync(s_identityTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(0, overlaps, "Two operations ran on one document at the same time.");
	}

	private static async Task AssertSharesALaneAsync(DocumentOperationScheduler scheduler, string firstPath, string secondPath, bool expectedShared)
	{
		var firstStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var allowFirstToFinish = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		Task<bool> first = scheduler.EnqueuePerDocumentAsync(
			DocumentUri.FromLocalPath(firstPath),

			async _ =>
			{
				firstStarted.TrySetResult(true);
				await allowFirstToFinish.Task.ConfigureAwait(false);

				return true;
			},

			CancellationToken.None
		);

		await firstStarted.Task.WaitAsync(s_identityTimeout).ConfigureAwait(false);

		Task<bool> second = scheduler.EnqueuePerDocumentAsync(DocumentUri.FromLocalPath(secondPath), static _ => Task.FromResult(true), CancellationToken.None);

		// A second operation on its own lane completes while the first still runs; one on the same lane cannot.
		Task completed = await Task.WhenAny(second, Task.Delay(TimeSpan.FromMilliseconds(300))).ConfigureAwait(false);

		Assert.AreEqual(!expectedShared, ReferenceEquals(completed, second));

		allowFirstToFinish.TrySetResult(true);

		await first.WaitAsync(s_identityTimeout).ConfigureAwait(false);
		await second.WaitAsync(s_identityTimeout).ConfigureAwait(false);
	}
}
