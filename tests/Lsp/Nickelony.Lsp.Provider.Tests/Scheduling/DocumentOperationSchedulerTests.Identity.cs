namespace Nickelony.Lsp.Provider.Tests;

public sealed partial class DocumentOperationSchedulerTests
{
	private static readonly TimeSpan s_identityTimeout = TestPolling.DefaultTimeout;

	private static DocumentOperationScheduler CreateSchedulerFor(DocumentIdentityPolicy identityPolicy) =>
		new(LanguageServerFeatureProviderOptions.Default with { IdentityPolicy = identityPolicy });

	private static DocumentIdentityPolicy CaseInsensitiveIdentityPolicy { get; } = new() { DefaultPathComparison = LocalPathComparisonPolicy.CaseInsensitive };

	private static DocumentIdentityPolicy CaseSensitiveIdentityPolicy { get; } = new() { DefaultPathComparison = LocalPathComparisonPolicy.CaseSensitive };

	[TestMethod]
	public async Task EnqueuePerDocumentAsync_ForTwoSpellingsThatTheIdentityCallsEqual_TakesOneLane()
	{
		DocumentOperationScheduler scheduler = CreateSchedulerFor(CaseInsensitiveIdentityPolicy);

		var lower = DocumentUri.FromLocalPath(TestPaths.Script("lane.ext"));
		var upper = DocumentUri.FromLocalPath(TestPaths.Script("LANE.EXT"));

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
		DocumentOperationScheduler scheduler = CreateSchedulerFor(CaseSensitiveIdentityPolicy);

		var lower = DocumentUri.FromLocalPath(TestPaths.Script("lane.ext"));
		var upper = DocumentUri.FromLocalPath(TestPaths.Script("LANE.EXT"));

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

		var identityPolicy = new DocumentIdentityPolicy
		{
			DefaultPathComparison = LocalPathComparisonPolicy.CaseSensitive,
			VolumePathComparisons = new Dictionary<string, LocalPathComparisonPolicy> { [volumeRoot] = LocalPathComparisonPolicy.CaseInsensitive },
		};

		DocumentOperationScheduler scheduler = CreateSchedulerFor(identityPolicy);

		await AssertSharesALaneAsync(
			scheduler,
			firstPath: Path.Combine(volumeRoot, "a.ext"),
			secondPath: Path.Combine(volumeRoot, "A.EXT"),
			expectedShared: true
		);

		await AssertSharesALaneAsync(scheduler, firstPath: TestPaths.Script("a.ext"), secondPath: TestPaths.Script("A.EXT"), expectedShared: false);
	}

	[TestMethod]
	public async Task EnqueuePerDocumentAsync_InAPolicyWithBothKindsOfVolume_SharesALaneOnlyWhereTheVolumeIgnoresCase()
	{
		string sensitiveVolume = Path.Combine(TestPaths.Root, "Sensitive");
		string insensitiveVolume = Path.Combine(TestPaths.Root, "Insensitive");

		DocumentOperationScheduler scheduler = CreateSchedulerFor(MixedVolumes(sensitiveVolume, insensitiveVolume));

		await AssertSharesALaneAsync(
			scheduler,
			firstPath: Path.Combine(insensitiveVolume, "a.ext"),
			secondPath: Path.Combine(insensitiveVolume, "A.EXT"),
			expectedShared: true
		);

		await AssertSharesALaneAsync(
			scheduler,
			firstPath: Path.Combine(sensitiveVolume, "a.ext"),
			secondPath: Path.Combine(sensitiveVolume, "A.EXT"),
			expectedShared: false
		);

		// The folder above a volume resolves the name of its root, so a spelling of the root in another case leads into the same volume.
		await AssertSharesALaneAsync(
			scheduler,
			firstPath: Path.Combine(sensitiveVolume, "a.ext"),
			secondPath: Path.Combine(sensitiveVolume.ToUpperInvariant(), "a.ext"),
			expectedShared: true
		);

		await AssertSharesALaneAsync(
			scheduler,
			firstPath: Path.Combine(sensitiveVolume, "a.ext"),
			secondPath: Path.Combine(sensitiveVolume.ToUpperInvariant(), "A.EXT"),
			expectedShared: false
		);
	}

	[TestMethod]
	public void ReserveCall_ForSpellingsAcrossTwoVolumes_SortsThemByTheComparerThatKeysTheLanes()
	{
		string sensitiveVolume = Path.Combine(TestPaths.Root, "Sensitive");
		string insensitiveVolume = Path.Combine(TestPaths.Root, "Insensitive");

		DocumentIdentityPolicy identityPolicy = MixedVolumes(sensitiveVolume, insensitiveVolume);
		DocumentOperationScheduler scheduler = CreateSchedulerFor(identityPolicy);

		DocumentUri[] spellings =
		[
			DocumentUri.FromLocalPath(Path.Combine(sensitiveVolume, "a.ext")),
			DocumentUri.FromLocalPath(Path.Combine(sensitiveVolume, "A.EXT")),
			DocumentUri.FromLocalPath(Path.Combine(insensitiveVolume, "a.ext")),
			DocumentUri.FromLocalPath(Path.Combine(insensitiveVolume, "A.EXT")),
			DocumentUri.FromLocalPath(Path.Combine(sensitiveVolume.ToUpperInvariant(), "b.ext")),
			DocumentUri.FromLocalPath(Path.Combine(sensitiveVolume, "b.ext")),
			DocumentUri.FromLocalPath(TestPaths.Script("c.ext")),
			DocumentUri.FromLocalPath(TestPaths.Script("C.EXT")),
		];

		var reservations = new List<CallOrderTracker.CallReservation>();

		foreach (DocumentUri left in spellings)
		{
			foreach (DocumentUri right in spellings)
			{
				CallOrderTracker.CallReservation reservation = scheduler.ReserveCall(left, right);
				CallOrderTracker.CallReservation reversed = scheduler.ReserveCall(right, left);

				reservations.Add(reservation);
				reservations.Add(reversed);

				DocumentUri[] claimed = reservation.Documents;

				if (identityPolicy.Comparer.Equals(left, right))
				{
					Assert.HasCount(1, claimed, "Two spellings of one document claim one lane.");
					continue;
				}

				Assert.HasCount(2, claimed);
				Assert.IsLessThan(0, identityPolicy.Comparer.Compare(claimed[0], claimed[1]), "The claimed documents follow the order of the comparer.");
				Assert.IsTrue(identityPolicy.Comparer.Equals(claimed[0], reversed.Documents[0]));
				Assert.IsTrue(identityPolicy.Comparer.Equals(claimed[1], reversed.Documents[1]));
			}
		}

		foreach (CallOrderTracker.CallReservation reservation in reservations)
			reservation.Complete();
	}

	[TestMethod]
	public async Task EnqueueExclusivePerDocumentAsync_ForRenamesBetweenTwoVolumes_NeverDeadlocksOrOverlapsOnALane()
	{
		string sensitiveVolume = Path.Combine(TestPaths.Root, "Sensitive");
		string insensitiveVolume = Path.Combine(TestPaths.Root, "Insensitive");

		DocumentIdentityPolicy identityPolicy = MixedVolumes(sensitiveVolume, insensitiveVolume);
		DocumentOperationScheduler scheduler = CreateSchedulerFor(identityPolicy);

		// The insensitive volume holds one document in two spellings, and the sensitive volume holds two documents.
		DocumentUri[] insensitive =
		[
			DocumentUri.FromLocalPath(Path.Combine(insensitiveVolume, "rename.ext")),
			DocumentUri.FromLocalPath(Path.Combine(insensitiveVolume, "RENAME.EXT")),
		];

		DocumentUri[] sensitive =
		[
			DocumentUri.FromLocalPath(Path.Combine(sensitiveVolume, "rename.ext")),
			DocumentUri.FromLocalPath(Path.Combine(sensitiveVolume, "RENAME.EXT")),
		];

		var laneOf = new Dictionary<DocumentUri, int>(identityPolicy.Comparer);

		foreach (DocumentUri uri in insensitive.Concat(sensitive))
			laneOf.TryAdd(uri, laneOf.Count);

		Assert.HasCount(3, laneOf, "The volumes must disagree about the case, or the lanes below prove little.");

		int[] occupancy = new int[laneOf.Count];
		int overlaps = 0;

		async Task<bool> OccupyAsync(DocumentUri uri)
		{
			int lane = laneOf[uri];

			if (Interlocked.Increment(ref occupancy[lane]) > 1)
				Interlocked.Increment(ref overlaps);

			await Task.Yield();

			Interlocked.Decrement(ref occupancy[lane]);
			return true;
		}

		var operations = new List<Task>();

		for (int i = 0; i < 200; i++)
		{
			DocumentUri source = insensitive[i % 2];
			DocumentUri destination = sensitive[i / 2 % 2];

			async Task<bool> RenameAsync(CancellationToken _)
			{
				await OccupyAsync(source).ConfigureAwait(false);
				return await OccupyAsync(destination).ConfigureAwait(false);
			}

			// The rename runs in both directions between the two volumes, with per-document work on each lane around it.
			operations.Add(
				i % 3 == 0
					? scheduler.EnqueueExclusivePerDocumentAsync(
						firstDocumentUri: destination,
						secondDocumentUri: source,
						operationAsync: RenameAsync,
						cancellationToken: CancellationToken.None
					)
					: scheduler.EnqueueExclusivePerDocumentAsync(
						firstDocumentUri: source,
						secondDocumentUri: destination,
						operationAsync: RenameAsync,
						cancellationToken: CancellationToken.None
					)
			);

			DocumentUri aroundInsensitive = insensitive[(i + 1) % 2];
			DocumentUri aroundSensitive = sensitive[(i + 1) % 2];

			operations.Add(scheduler.EnqueuePerDocumentAsync(aroundInsensitive, _ => OccupyAsync(aroundInsensitive), CancellationToken.None));
			operations.Add(scheduler.EnqueuePerDocumentAsync(aroundSensitive, _ => OccupyAsync(aroundSensitive), CancellationToken.None));
		}

		await Task.WhenAll(operations).WaitAsync(s_identityTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(0, overlaps, "Two operations ran on one lane at the same time.");
	}

	[TestMethod]
	public void ReserveCall_ForARenameInBothDirections_ClaimsTheDocumentsInOneOrder()
	{
		DocumentOperationScheduler scheduler = CreateSchedulerFor(CaseSensitiveIdentityPolicy);

		var first = DocumentUri.FromLocalPath(TestPaths.Script("first.ext"));
		var second = DocumentUri.FromLocalPath(TestPaths.Script("second.ext"));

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
		DocumentIdentityPolicy identityPolicy = CaseInsensitiveIdentityPolicy;
		DocumentOperationScheduler scheduler = CreateSchedulerFor(identityPolicy);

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

				if (identityPolicy.Comparer.Equals(left, right))
				{
					Assert.HasCount(1, claimed, "Two spellings of one document claim one lane.");
					continue;
				}

				Assert.HasCount(2, claimed);
				Assert.IsLessThan(0, identityPolicy.Comparer.Compare(claimed[0], claimed[1]), "The claimed documents follow the order of the comparer.");

				// The same pair in the other direction claims the same two documents in the same order.
				CallOrderTracker.CallReservation reversed = scheduler.ReserveCall(right, left);
				reservations.Add(reversed);

				Assert.IsTrue(identityPolicy.Comparer.Equals(claimed[0], reversed.Documents[0]));
				Assert.IsTrue(identityPolicy.Comparer.Equals(claimed[1], reversed.Documents[1]));
			}
		}

		foreach (CallOrderTracker.CallReservation reservation in reservations)
			reservation.Complete();
	}

	[TestMethod]
	public async Task EnqueueExclusivePerDocumentAsync_ForRenamesInBothDirections_NeverDeadlocksOrOverlapsOnADocument()
	{
		DocumentOperationScheduler scheduler = CreateSchedulerFor(CaseInsensitiveIdentityPolicy);

		// Each document has two spellings that the identity calls equal.
		DocumentUri[] first =
		[
			DocumentUri.FromLocalPath(TestPaths.Script("rename-a.ext")),
			DocumentUri.FromLocalPath(TestPaths.Script("RENAME-A.EXT")),
		];

		DocumentUri[] second =
		[
			DocumentUri.FromLocalPath(TestPaths.Script("rename-b.ext")),
			DocumentUri.FromLocalPath(TestPaths.Script("RENAME-B.EXT")),
		];

		int[] occupancy = new int[2];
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
			DocumentUri destination = second[i / 2 % 2];

			// The rename runs in both directions between the two documents, in any spelling, with per-document work on each of them around it.
			operations.Add(
				i % 3 == 0
					? scheduler.EnqueueExclusivePerDocumentAsync(
						firstDocumentUri: destination,
						secondDocumentUri: source,
						operationAsync: RenameAsync,
						cancellationToken: CancellationToken.None
					)
					: scheduler.EnqueueExclusivePerDocumentAsync(
						firstDocumentUri: source,
						secondDocumentUri: destination,
						operationAsync: RenameAsync,
						cancellationToken: CancellationToken.None
					)
			);

			operations.Add(scheduler.EnqueuePerDocumentAsync(first[(i + 1) % 2], _ => OccupyAsync(0), CancellationToken.None));
			operations.Add(scheduler.EnqueuePerDocumentAsync(second[(i + 1) % 2], _ => OccupyAsync(1), CancellationToken.None));
		}

		await Task.WhenAll(operations).WaitAsync(s_identityTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(0, overlaps, "Two operations ran on one document at the same time.");
	}

	// A case-insensitive default over one case-sensitive and one case-insensitive volume.
	private static DocumentIdentityPolicy MixedVolumes(string sensitiveVolume, string insensitiveVolume)
	{
		return new()
		{
			DefaultPathComparison = LocalPathComparisonPolicy.CaseInsensitive,

			VolumePathComparisons = new Dictionary<string, LocalPathComparisonPolicy>
			{
				[sensitiveVolume] = LocalPathComparisonPolicy.CaseSensitive,
				[insensitiveVolume] = LocalPathComparisonPolicy.CaseInsensitive,
			},
		};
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

		Task<bool> second = scheduler.EnqueuePerDocumentAsync(
			DocumentUri.FromLocalPath(secondPath),
			static _ => Task.FromResult(true),
			CancellationToken.None
		);

		if (expectedShared)
		{
			// An operation on the lane of the first cannot start while the first runs, so the window only proves an absence.
			Task completed = await Task.WhenAny(second, Task.Delay(TestPolling.AbsenceWindow)).ConfigureAwait(false);
			Assert.AreNotSame(second, completed, "The second operation ran while the first held the lane.");
		}
		else
		{
			// An operation on a lane of its own completes while the first still runs, so the wait ends when it does.
			Task completed = await Task.WhenAny(second, Task.Delay(s_identityTimeout)).ConfigureAwait(false);
			Assert.AreSame(second, completed, "The second operation waited for the first, which holds another lane.");
		}

		allowFirstToFinish.TrySetResult(true);

		await first.WaitAsync(s_identityTimeout).ConfigureAwait(false);
		await second.WaitAsync(s_identityTimeout).ConfigureAwait(false);
	}
}
