namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers the keyed set of tracked records: lookup under the path policy, access ordering,
/// idle eviction and the restart marking.
/// </summary>
[TestClass]
public sealed class TrackedDocumentSetTests
{
	private sealed class TestHost(LocalPathComparisonPolicy? pathComparison = null)
	{
		private readonly object _syncRoot = new();

		internal TrackedDocumentSet Create() =>
			new(_syncRoot, new DocumentIdentityPolicy { DefaultPathComparison = pathComparison ?? LocalPathComparisonPolicy.CaseSensitive });

		internal T Locked<T>(Func<T> action)
		{
			lock (_syncRoot)
				return action();
		}

		internal void Locked(Action action)
		{
			lock (_syncRoot)
				action();
		}
	}

	private static TrackedDocumentState NewState(
		string fileName,
		long accessStamp = 1,
		bool isOpen = true,
		int openLeases = 0,
		int requestLeases = 0,
		string content = "content"
	)
	{
		string path = TestPaths.Script(fileName);

		return new TrackedDocumentState(
			new TrackedDocumentDescriptor(
				DocumentUri: DocumentUri.FromLocalPath(path),
				content,
				Version: 1,
				isOpen,
				OpenLeaseCount: openLeases,
				RequestLeaseCount: requestLeases,
				LastAccessStamp: accessStamp
			)
		);
	}

	private static (TestHost TestHost, TrackedDocumentSet Set) CreateSet(LocalPathComparisonPolicy? pathComparison = null)
	{
		var fixture = new TestHost(pathComparison);
		return (fixture, fixture.Create());
	}

	[TestMethod]
	public void NextAccessStamp_IncreasesWithEveryCall()
	{
		(TestHost fixture, TrackedDocumentSet set) = CreateSet();

		long first = fixture.Locked(set.NextAccessStamp);
		long second = fixture.Locked(set.NextAccessStamp);
		long third = fixture.Locked(set.NextAccessStamp);

		Assert.IsLessThan(second, first);
		Assert.IsLessThan(third, second);
	}

	[TestMethod]
	public void Set_ThenTryGetAndContains_FindTheRecordByItsPath()
	{
		(TestHost fixture, TrackedDocumentSet set) = CreateSet();
		TrackedDocumentState state = NewState("a.test");

		fixture.Locked(() =>
		{
			set.Set(state.DocumentUri, state);
			return 0;
		});

		TrackedDocumentState? found = null;

		Assert.IsTrue(fixture.Locked(() => set.TryGet(state.DocumentUri, out found)));
		Assert.AreSame(state, found);
		Assert.IsTrue(fixture.Locked(() => set.Contains(state.DocumentUri)));
		Assert.IsFalse(fixture.Locked(() => set.Contains(DocumentUri.FromLocalPath(TestPaths.Script("missing.test")))));
	}

	[TestMethod]
	public void Set_ForAPathThatIsTrackedAlready_ReplacesTheRecord()
	{
		(TestHost fixture, TrackedDocumentSet set) = CreateSet();

		TrackedDocumentState original = NewState("a.test", content: "original");
		TrackedDocumentState replacement = NewState("a.test", content: "replacement");

		fixture.Locked(() =>
		{
			set.Set(original.DocumentUri, original);
			set.Set(replacement.DocumentUri, replacement);

			return 0;
		});

		TrackedDocumentState? found = null;

		Assert.IsTrue(fixture.Locked(() => set.TryGet(original.DocumentUri, out found)));
		Assert.AreSame(replacement, found);
	}

	[TestMethod]
	public void Remove_ForgetsTheRecordAndReportsWhetherItWasTracked()
	{
		(TestHost fixture, TrackedDocumentSet set) = CreateSet();
		TrackedDocumentState state = NewState("a.test");

		fixture.Locked(() =>
		{
			set.Set(state.DocumentUri, state);
			return 0;
		});

		Assert.IsTrue(fixture.Locked(() => set.Remove(state.DocumentUri)));
		Assert.IsFalse(fixture.Locked(() => set.Remove(state.DocumentUri)));
		Assert.IsFalse(fixture.Locked(() => set.Contains(state.DocumentUri)));
	}

	[TestMethod]
	public void Lookup_FollowsTheDocumentIdentity()
	{
		(TestHost insensitiveTestHost, TrackedDocumentSet insensitive) = CreateSet(LocalPathComparisonPolicy.CaseInsensitive);
		(TestHost sensitiveTestHost, TrackedDocumentSet sensitive) = CreateSet(LocalPathComparisonPolicy.CaseSensitive);

		TrackedDocumentState lower = NewState("case.test");
		var upperPath = DocumentUri.FromLocalPath(TestPaths.Script("CASE.test"));

		insensitiveTestHost.Locked(() =>
		{
			insensitive.Set(lower.DocumentUri, lower);
			return 0;
		});

		sensitiveTestHost.Locked(() =>
		{
			sensitive.Set(lower.DocumentUri, lower);
			return 0;
		});

		Assert.IsTrue(insensitiveTestHost.Locked(() => insensitive.Contains(upperPath)));
		Assert.IsFalse(sensitiveTestHost.Locked(() => sensitive.Contains(upperPath)));
	}

	[TestMethod]
	public void GetOpenSnapshots_ReturnsOnlyOpenRecordsInOrdinalPathOrder()
	{
		(TestHost fixture, TrackedDocumentSet set) = CreateSet();

		TrackedDocumentState b = NewState("b.test");
		TrackedDocumentState closed = NewState("closed.test", isOpen: false);
		TrackedDocumentState a = NewState("a.test");

		fixture.Locked(() =>
		{
			set.Set(b.DocumentUri, b);
			set.Set(closed.DocumentUri, closed);
			set.Set(a.DocumentUri, a);

			return 0;
		});

		IReadOnlyList<MirroredDocumentSnapshot> snapshots = fixture.Locked(set.GetOpenSnapshots);

		Assert.AreSequenceEqual([a.DocumentUri, b.DocumentUri], [.. snapshots.Select(static snapshot => snapshot.DocumentUri)]);
	}

	[TestMethod]
	public void TrimIdle_EvictsTheOldestIdleRecordsFirstAndReturnsOnlyTheOpenOnes()
	{
		(TestHost fixture, TrackedDocumentSet set) = CreateSet();

		TrackedDocumentState oldestOpen = NewState("oldest.test", accessStamp: 1);
		TrackedDocumentState middleClosed = NewState("middle.test", accessStamp: 2, isOpen: false);
		TrackedDocumentState newest = NewState("newest.test", accessStamp: 3);

		fixture.Locked(() =>
		{
			set.Set(oldestOpen.DocumentUri, oldestOpen);
			set.Set(middleClosed.DocumentUri, middleClosed);
			set.Set(newest.DocumentUri, newest);

			return 0;
		});

		IReadOnlyList<MirroredDocumentSnapshot> evicted = fixture.Locked(() => set.TrimIdle(maxCount: 1));

		Assert.AreSame(oldestOpen.DocumentUri, Assert.ContainsSingle(evicted).DocumentUri);
		Assert.IsFalse(fixture.Locked(() => set.Contains(oldestOpen.DocumentUri)));
		Assert.IsFalse(fixture.Locked(() => set.Contains(middleClosed.DocumentUri)));
		Assert.IsTrue(fixture.Locked(() => set.Contains(newest.DocumentUri)));
	}

	[TestMethod]
	public void TrimIdle_NeverEvictsARecordThatHoldsALease()
	{
		(TestHost fixture, TrackedDocumentSet set) = CreateSet();

		TrackedDocumentState opened = NewState("opened.test", accessStamp: 1, openLeases: 1);
		TrackedDocumentState requested = NewState("requested.test", accessStamp: 2, requestLeases: 1);
		TrackedDocumentState idle = NewState("idle.test", accessStamp: 3);

		fixture.Locked(() =>
		{
			set.Set(opened.DocumentUri, opened);
			set.Set(requested.DocumentUri, requested);
			set.Set(idle.DocumentUri, idle);

			return 0;
		});

		IReadOnlyList<MirroredDocumentSnapshot> evicted = fixture.Locked(() => set.TrimIdle(maxCount: 0));

		Assert.AreSame(idle.DocumentUri, Assert.ContainsSingle(evicted).DocumentUri);
		Assert.IsTrue(fixture.Locked(() => set.Contains(opened.DocumentUri)));
		Assert.IsTrue(fixture.Locked(() => set.Contains(requested.DocumentUri)));
	}

	[TestMethod]
	public void TrimIdle_WhenTheSetIsWithinTheLimit_EvictsNothing()
	{
		(TestHost fixture, TrackedDocumentSet set) = CreateSet();

		TrackedDocumentState first = NewState("first.test", accessStamp: 1);
		TrackedDocumentState second = NewState("second.test", accessStamp: 2);

		fixture.Locked(() =>
		{
			set.Set(first.DocumentUri, first);
			set.Set(second.DocumentUri, second);

			return 0;
		});

		Assert.IsEmpty(fixture.Locked(() => set.TrimIdle(maxCount: 2)));
		Assert.IsTrue(fixture.Locked(() => set.Contains(first.DocumentUri)));
		Assert.IsTrue(fixture.Locked(() => set.Contains(second.DocumentUri)));
	}

	[TestMethod]
	public void TrimIdle_WhenOnlyFewRecordsAreIdle_EvictsNothing()
	{
		(TestHost fixture, TrackedDocumentSet set) = CreateSet();

		TrackedDocumentState leased = NewState("leased.test", accessStamp: 1, openLeases: 1);
		TrackedDocumentState idle = NewState("idle.test", accessStamp: 2);

		fixture.Locked(() =>
		{
			set.Set(leased.DocumentUri, leased);
			set.Set(idle.DocumentUri, idle);

			return 0;
		});

		// Two records exceed the limit of one, but only one of them is idle, so the idle count is already within it.
		Assert.IsEmpty(fixture.Locked(() => set.TrimIdle(maxCount: 1)));
		Assert.IsTrue(fixture.Locked(() => set.Contains(idle.DocumentUri)));
	}

	[TestMethod]
	public void IdleCount_CountsTheRecordsThatHoldNoLease()
	{
		(TestHost fixture, TrackedDocumentSet set) = CreateSet();

		TrackedDocumentState idle = NewState("idle.test");
		TrackedDocumentState opened = NewState("opened.test", openLeases: 1);
		TrackedDocumentState requested = NewState("requested.test", requestLeases: 1);

		fixture.Locked(() =>
		{
			set.Set(idle.DocumentUri, idle);
			set.Set(opened.DocumentUri, opened);
			set.Set(requested.DocumentUri, requested);
		});

		Assert.AreEqual(1, fixture.Locked(() => set.IdleCount));
	}

	[TestMethod]
	public void IdleCount_FollowsTheLeaseChangesOfATrackedRecord()
	{
		(TestHost fixture, TrackedDocumentSet set) = CreateSet();
		TrackedDocumentState state = NewState("a.test");

		fixture.Locked(() => set.Set(state.DocumentUri, state));

		fixture.Locked(() => set.AcquireOpenLease(state));
		Assert.AreEqual(0, fixture.Locked(() => set.IdleCount));

		fixture.Locked(() => set.AcquireRequestLease(state));
		Assert.AreEqual(0, fixture.Locked(() => set.IdleCount));

		fixture.Locked(() => set.ReleaseOpenLease(state));
		Assert.AreEqual(0, fixture.Locked(() => set.IdleCount));

		fixture.Locked(() => set.ReleaseRequestLease(state));
		Assert.AreEqual(1, fixture.Locked(() => set.IdleCount));

		// A release with no lease to release changes nothing.
		fixture.Locked(() => set.ReleaseRequestLease(state));
		fixture.Locked(() => set.ReleaseOpenLease(state));

		Assert.AreEqual(1, fixture.Locked(() => set.IdleCount));
	}

	[TestMethod]
	public void IdleCount_FollowsTheRecordsThatEnterReplaceAndLeaveTheSet()
	{
		(TestHost fixture, TrackedDocumentSet set) = CreateSet();

		TrackedDocumentState idle = NewState("a.test");
		TrackedDocumentState leased = NewState("a.test", openLeases: 1);

		fixture.Locked(() => set.Set(idle.DocumentUri, idle));
		Assert.AreEqual(1, fixture.Locked(() => set.IdleCount));

		fixture.Locked(() => set.Set(leased.DocumentUri, leased));
		Assert.AreEqual(0, fixture.Locked(() => set.IdleCount));

		fixture.Locked(() => set.Set(idle.DocumentUri, idle));
		Assert.AreEqual(1, fixture.Locked(() => set.IdleCount));

		Assert.IsFalse(fixture.Locked(() => set.Remove(DocumentUri.FromLocalPath(TestPaths.Script("missing.test")))));
		Assert.AreEqual(1, fixture.Locked(() => set.IdleCount));

		Assert.IsTrue(fixture.Locked(() => set.Remove(idle.DocumentUri)));
		Assert.AreEqual(0, fixture.Locked(() => set.IdleCount));
	}

	[TestMethod]
	public void TrimIdle_AfterLeaseChanges_EvictsExactlyTheRecordsThatAreIdleNow()
	{
		(TestHost fixture, TrackedDocumentSet set) = CreateSet();

		TrackedDocumentState oldest = NewState("oldest.test", accessStamp: 1);
		TrackedDocumentState middle = NewState("middle.test", accessStamp: 2);
		TrackedDocumentState newest = NewState("newest.test", accessStamp: 3);

		fixture.Locked(() =>
		{
			set.Set(oldest.DocumentUri, oldest);
			set.Set(middle.DocumentUri, middle);
			set.Set(newest.DocumentUri, newest);

			set.AcquireRequestLease(oldest);
		});

		// The oldest record is busy, so only the two newer ones count against the limit of one.
		IReadOnlyList<MirroredDocumentSnapshot> firstTrim = fixture.Locked(() => set.TrimIdle(maxCount: 1));

		Assert.AreSame(middle.DocumentUri, Assert.ContainsSingle(firstTrim).DocumentUri);
		Assert.IsTrue(fixture.Locked(() => set.Contains(oldest.DocumentUri)));

		fixture.Locked(() => set.ReleaseRequestLease(oldest));

		IReadOnlyList<MirroredDocumentSnapshot> secondTrim = fixture.Locked(() => set.TrimIdle(maxCount: 1));

		Assert.AreSame(oldest.DocumentUri, Assert.ContainsSingle(secondTrim).DocumentUri);
		Assert.AreEqual(1, fixture.Locked(() => set.IdleCount));
	}

	[TestMethod]
	public void IdleCount_AfterAnySequenceOfOperations_EqualsTheRecordsThatHoldNoLease()
	{
		(TestHost fixture, TrackedDocumentSet set) = CreateSet();

		var random = new Random(20260104);
		var model = new Dictionary<string, TrackedDocumentState>();

		long nextStamp = 1;

		for (int step = 0; step < 4000; step++)
		{
			string path = TestPaths.Script($"doc{random.Next(12)}.test");
			model.TryGetValue(path, out TrackedDocumentState? tracked);

			switch (random.Next(7))
			{
				case 0:
					TrackedDocumentState created = NewState(
						fileName: Path.GetFileName(path),
						accessStamp: nextStamp++,
						openLeases: random.Next(2),
						requestLeases: random.Next(2)
					);

					fixture.Locked(() => set.Set(created.DocumentUri, created));
					model[path] = created;
					break;

				case 1:
					fixture.Locked(() => set.Remove(DocumentUri.FromLocalPath(path)));
					model.Remove(path);
					break;

				case 2 when tracked is { } leased:
					fixture.Locked(() => set.AcquireOpenLease(leased));
					break;

				case 3 when tracked is { } leased:
					fixture.Locked(() => set.AcquireRequestLease(leased));
					break;

				case 4 when tracked is { } leased:
					fixture.Locked(() => set.ReleaseOpenLease(leased));
					break;

				case 5 when tracked is { } leased:
					fixture.Locked(() => set.ReleaseRequestLease(leased));
					break;

				case 6:
					int limit = random.Next(5);

					List<string> idlePaths =
					[
						.. model
							.Values.Where(static state => state.Leases.IsIdle)
							.OrderBy(static state => state.LastAccessStamp)
							.Select(static state => state.DocumentUri.LocalPath!),
					];

					// The trim evicts the oldest idle records until the limit remains.
					List<string> expected = idlePaths.Count > limit ? idlePaths[..(idlePaths.Count - limit)] : [];

					IReadOnlyList<MirroredDocumentSnapshot> evicted = fixture.Locked(() => set.TrimIdle(limit));

					// A snapshot exists only for an evicted record that is open, and every record here is open.
					Assert.AreSequenceEqual(expected, [.. evicted.Select(static snapshot => snapshot.DocumentUri.LocalPath!)]);

					foreach (string evictedPath in expected)
						model.Remove(evictedPath);

					break;
			}

			Assert.AreEqual(model.Values.Count(static state => state.Leases.IsIdle), fixture.Locked(() => set.IdleCount), $"after step {step}");
		}
	}

	[TestMethod]
	public void MarkAllClosedForRestart_ClosesEveryRecordAndReturnsOnlyThoseThatHoldALease()
	{
		(TestHost fixture, TrackedDocumentSet set) = CreateSet();

		TrackedDocumentState hostOpen = NewState("host.test", openLeases: 1);
		TrackedDocumentState requestOnly = NewState("request.test", requestLeases: 1);
		TrackedDocumentState idle = NewState("idle.test");

		fixture.Locked(() =>
		{
			set.Set(hostOpen.DocumentUri, hostOpen);
			set.Set(requestOnly.DocumentUri, requestOnly);
			set.Set(idle.DocumentUri, idle);

			return 0;
		});

		IReadOnlyList<MirroredDocumentSnapshot> toReopen = fixture.Locked(set.MarkAllClosedForRestart);

		Assert.AreSequenceEqual(
			[hostOpen.DocumentUri, requestOnly.DocumentUri],
			toReopen.Select(static snapshot => snapshot.DocumentUri),
			SequenceOrder.InAnyOrder
		);

		Assert.IsFalse(hostOpen.IsOpen);
		Assert.IsFalse(requestOnly.IsOpen);
		Assert.IsFalse(idle.IsOpen);
	}
}
