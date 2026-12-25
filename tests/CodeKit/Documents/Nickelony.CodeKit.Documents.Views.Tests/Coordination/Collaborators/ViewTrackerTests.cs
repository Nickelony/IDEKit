using System.Collections.Concurrent;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Toolkit.AsyncCoordination.Teardown;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Tests;

/// <summary>Covers the view tracker's registration, indexing, recording and drain rules directly.</summary>
[TestClass]
public sealed class ViewTrackerTests
{
	private sealed class TestHost
	{
		// Two snapshots of one name are of one document.
		private static readonly ConcurrentDictionary<string, DocumentKey> s_keys = [];

		internal TestHost()
		{
			Gate = new StopGate<Task>(SyncRoot, owner: this);

			Tracker = new ViewTracker(
				SyncRoot,
				stopGate: Gate,

				options: new DocumentStoreOptions
				{
					IdentityPolicy = new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseSensitive },
				},

				onApplyRequested: static (_, _) => { }
			);
		}

		internal object SyncRoot { get; } = new();

		internal StopGate<Task> Gate { get; }

		internal ViewTracker Tracker { get; }

		internal static DocumentSnapshot Snapshot(string documentId, long version = 1, DocumentKey? key = null) =>
			TestSnapshots.Create(document: documentId, content: "content", version, documentKey: key ?? KeyOf(documentId));

		private static DocumentKey KeyOf(string documentId) => s_keys.GetOrAdd(documentId, _ => new DocumentKey(Guid.NewGuid()));

		internal ViewEntry Register(IDocumentView view, DocumentSnapshot snapshot)
		{
			ViewTracker.RegisterResult result = Tracker.Register(view, view.ViewId, snapshot);
			return result.Entry ?? throw new InvalidOperationException("The view was not registered.");
		}

		internal void BeginStop()
		{
			lock (SyncRoot)
				Gate.TryStop(static _ => Task.CompletedTask, out _);
		}
	}

	[TestMethod]
	public void Register_IndexesTheViewByInstanceIdAndDocument()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("a");

		fixture.Register(view, TestHost.Snapshot("doc"));

		Assert.IsTrue(fixture.Tracker.Contains(view));
		Assert.AreEqual(TestDocumentUris.Of("doc"), fixture.Tracker.GetDocumentUri(view));
		Assert.AreSequenceEqual([view], fixture.Tracker.GetPeers(TestDocumentUris.Of("doc"), sourceView: null));
		Assert.AreEqual(ViewTracker.Claim.ViewRegistered, fixture.Tracker.FindClaim(view, "a"));
	}

	[TestMethod]
	public void Register_ForTheSameInstance_ReportsAlreadyRegisteredWithoutClosingIt()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("a");

		fixture.Register(view, TestHost.Snapshot("doc"));

		ViewTracker.RegisterResult result = fixture.Tracker.Register(view, "a", TestHost.Snapshot("doc"));

		Assert.IsNull(result.Entry);
		Assert.IsTrue(result.AlreadyRegistered);
		Assert.IsFalse(result.CloseDuplicateAttachment);
	}

	[TestMethod]
	public void Register_ForAnotherViewWithTheSameId_AsksTheCallerToCloseTheDuplicate()
	{
		var fixture = new TestHost();

		fixture.Register(new FakeDocumentView("a"), TestHost.Snapshot("doc"));

		var duplicate = new FakeDocumentView("a");

		ViewTracker.RegisterResult result = fixture.Tracker.Register(duplicate, "a", TestHost.Snapshot("doc"));

		Assert.IsNull(result.Entry);
		Assert.IsTrue(result.AlreadyRegistered);
		Assert.IsTrue(result.CloseDuplicateAttachment);
		Assert.IsFalse(fixture.Tracker.Contains(duplicate));
		Assert.AreEqual(ViewTracker.Claim.ViewIdInUse, fixture.Tracker.FindClaim(duplicate, "a"));
	}

	[TestMethod]
	public void FindClaim_ForAnUnknownViewAndId_ReportsNone()
	{
		var fixture = new TestHost();
		Assert.AreEqual(ViewTracker.Claim.None, fixture.Tracker.FindClaim(new FakeDocumentView("a"), "a"));
	}

	[TestMethod]
	public void ClaimAttach_ForAnUnregisteredView_GrantsTheClaim()
	{
		var fixture = new TestHost();

		Assert.AreEqual(ViewTracker.AttachClaimKind.Granted, fixture.Tracker.ClaimAttach(new FakeDocumentView("a"), out Task? attachInFlight));
		Assert.IsNull(attachInFlight);
	}

	[TestMethod]
	public void ClaimAttach_ForARegisteredView_ReportsItRegistered()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("a");

		fixture.Register(view, TestHost.Snapshot("doc"));

		Assert.AreEqual(ViewTracker.AttachClaimKind.ViewRegistered, fixture.Tracker.ClaimAttach(view, out _));
	}

	[TestMethod]
	public void ClaimAttach_AfterTheStopBegan_Throws()
	{
		var fixture = new TestHost();

		fixture.BeginStop();

		Assert.ThrowsExactly<ObjectDisposedException>(() => fixture.Tracker.ClaimAttach(new FakeDocumentView("a"), out _));
	}

	[TestMethod]
	public async Task ClaimAttach_ForAViewWhoseAttachIsInFlight_HandsBackTheTaskThatEndsWithTheAttach()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("a");

		Assert.AreEqual(ViewTracker.AttachClaimKind.Granted, fixture.Tracker.ClaimAttach(view, out _));
		Assert.AreEqual(ViewTracker.AttachClaimKind.AttachInFlight, fixture.Tracker.ClaimAttach(view, out Task? attachInFlight));
		Assert.IsNotNull(attachInFlight);
		Assert.IsFalse(attachInFlight.IsCompleted);

		fixture.Tracker.EndAttach(view);

		await attachInFlight.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
		Assert.AreEqual(ViewTracker.AttachClaimKind.Granted, fixture.Tracker.ClaimAttach(view, out _));
	}

	[TestMethod]
	public void ClaimAttach_ForAnotherViewWhileAnAttachIsInFlight_GrantsTheClaim()
	{
		var fixture = new TestHost();

		Assert.AreEqual(ViewTracker.AttachClaimKind.Granted, fixture.Tracker.ClaimAttach(new FakeDocumentView("a"), out _));
		Assert.AreEqual(ViewTracker.AttachClaimKind.Granted, fixture.Tracker.ClaimAttach(new FakeDocumentView("b"), out _));
	}

	[TestMethod]
	public void Register_AfterTheTeardownSnapshot_IsRejectedAndLeavesNothingRegistered()
	{
		var fixture = new TestHost();
		var early = new FakeDocumentView("early");

		fixture.Register(early, TestHost.Snapshot("doc"));
		fixture.BeginStop();

		KeyValuePair<IDocumentView, ViewEntry>[] drained;

		lock (fixture.SyncRoot)
			drained = fixture.Tracker.Drain();

		var late = new FakeDocumentView("late");

		Assert.ThrowsExactly<ObjectDisposedException>(() => fixture.Tracker.Register(late, "late", TestHost.Snapshot("doc")));

		Assert.HasCount(1, drained);
		Assert.AreSame(early, drained[0].Key);
		Assert.IsEmpty(fixture.Tracker.GetRegisteredViews());
		Assert.IsFalse(fixture.Tracker.Contains(late));
	}

	[TestMethod]
	public void Drain_ReturnsEveryRegistrationAndEmptiesEveryIndex()
	{
		var fixture = new TestHost();
		var first = new FakeDocumentView("a");
		var second = new FakeDocumentView("b");

		fixture.Register(first, TestHost.Snapshot("doc-one"));
		fixture.Register(second, TestHost.Snapshot("doc-two"));

		KeyValuePair<IDocumentView, ViewEntry>[] drained = fixture.Tracker.Drain();

		Assert.HasCount(2, drained);
		Assert.IsEmpty(fixture.Tracker.GetRegisteredViews());
		Assert.IsEmpty(fixture.Tracker.GetPeers(TestDocumentUris.Of("doc-one"), sourceView: null));
		Assert.IsEmpty(fixture.Tracker.GetPeers(TestDocumentUris.Of("doc-two"), sourceView: null));
		Assert.AreEqual(ViewTracker.Claim.None, fixture.Tracker.FindClaim(first, "a"));
		Assert.AreEqual(ViewTracker.Claim.None, fixture.Tracker.FindClaim(second, "b"));
	}

	[TestMethod]
	public void Register_WaitingForTheLockWhileTheStopDrains_IsRejectedAndLeavesNothingRegistered()
	{
		var fixture = new TestHost();
		var late = new FakeDocumentView("late");

		ObjectDisposedException? rejection = null;
		Thread registrar;

		using var registering = new ManualResetEventSlim();

		lock (fixture.SyncRoot)
		{
			registrar = new Thread(() =>
			{
				try
				{
					registering.Set();
					fixture.Tracker.Register(late, "late", TestHost.Snapshot("doc"));
				}
				catch (ObjectDisposedException exception)
				{
					rejection = exception;
				}
			});

			registrar.Start();

			// The registrar signals right before Register, whose first action is to take the lock that this thread holds, so it parks on the
			// lock until the stop has drained; whichever side reaches the lock first, the stop check inside the lock must see the stop.
			Assert.IsTrue(registering.Wait(TestPolling.DefaultTimeout), "The registrar must reach the Register call.");

			fixture.Gate.TryStop(static _ => Task.CompletedTask, out _);
			fixture.Tracker.Drain();
		}

		Assert.IsTrue(registrar.Join(TestPolling.DefaultTimeout), "The registrar must finish once the lock is free.");
		Assert.IsNotNull(rejection);
		Assert.Contains(nameof(ViewTrackerTests.TestHost), rejection.ObjectName ?? string.Empty);
		Assert.IsEmpty(fixture.Tracker.GetRegisteredViews());
		Assert.IsFalse(fixture.Tracker.Contains(late));
	}

	[TestMethod]
	public void IsRegisteredAndNotStopping_AfterTheStopBegan_ReturnsFalseForARegisteredView()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("a");

		fixture.Register(view, TestHost.Snapshot("doc"));

		Assert.IsTrue(fixture.Tracker.IsRegisteredAndNotStopping(view));

		fixture.BeginStop();

		Assert.IsFalse(fixture.Tracker.IsRegisteredAndNotStopping(view));
		Assert.IsTrue(fixture.Tracker.Contains(view));
	}

	[TestMethod]
	public void Remove_ReturnsTheRegistrationAndClearsEveryIndex()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("a");

		ViewEntry registration = fixture.Register(view, TestHost.Snapshot("doc"));

		Assert.AreSame(registration, fixture.Tracker.Remove(view));
		Assert.IsNull(fixture.Tracker.Remove(view));
		Assert.IsFalse(fixture.Tracker.Contains(view));
		Assert.IsEmpty(fixture.Tracker.GetPeers(TestDocumentUris.Of("doc"), sourceView: null));
		Assert.AreEqual(ViewTracker.Claim.None, fixture.Tracker.FindClaim(view, "a"));
	}

	[TestMethod]
	public void RemoveIfCurrent_ForAReplacedRegistration_KeepsTheNewOne()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("a");

		ViewEntry first = fixture.Register(view, TestHost.Snapshot("doc"));

		fixture.Tracker.Remove(view);

		ViewEntry second = fixture.Register(view, TestHost.Snapshot("doc"));

		Assert.IsFalse(fixture.Tracker.RemoveIfCurrent(view, first));
		Assert.IsTrue(fixture.Tracker.IsCurrent(view, second));
		Assert.IsFalse(fixture.Tracker.IsCurrent(view, first));
		Assert.IsTrue(fixture.Tracker.RemoveIfCurrent(view, second));
	}

	[TestMethod]
	public void GetPeers_WithASourceView_LeavesItOut()
	{
		var fixture = new TestHost();
		var source = new FakeDocumentView("a");
		var peer = new FakeDocumentView("b");

		fixture.Register(source, TestHost.Snapshot("doc"));
		fixture.Register(peer, TestHost.Snapshot("doc"));

		Assert.AreSequenceEqual([peer], fixture.Tracker.GetPeers(TestDocumentUris.Of("doc"), source));
		Assert.HasCount(2, fixture.Tracker.GetPeers(TestDocumentUris.Of("doc"), sourceView: null));
	}

	[TestMethod]
	public void UpdateIdentity_MovesTheViewToTheNewDocumentAndClearsItsUnsynchronizedState()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("a");
		var failure = new DocumentOperationFailure("code", "message");

		DocumentSnapshot opened = TestHost.Snapshot("old");

		fixture.Register(view, opened);
		fixture.Tracker.RecordFailure(view, failure);

		DocumentSnapshot renamed = TestHost.Snapshot("new", version: 5, key: opened.DocumentKey);

		fixture.Tracker.UpdateIdentity(view, renamed);

		Assert.IsEmpty(fixture.Tracker.GetPeers(TestDocumentUris.Of("old"), sourceView: null));
		Assert.AreSequenceEqual([view], fixture.Tracker.GetPeers(TestDocumentUris.Of("new"), sourceView: null));
		Assert.AreSequenceEqual([view], fixture.Tracker.GetPeersByDocumentKey(renamed.DocumentKey));
		Assert.AreEqual(TestDocumentUris.Of("new"), fixture.Tracker.GetDocumentUri(view));
		Assert.IsFalse(fixture.Tracker.IsMarkedUnsynchronized(view));
		Assert.IsFalse(fixture.Tracker.IsBehind(view, TestHost.Snapshot("doc", version: 5)));
	}

	[TestMethod]
	public void UpdateIdentity_ToAnotherDocumentKey_LeavesTheRegistrationAlone()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("a");

		fixture.Register(view, TestHost.Snapshot("old"));
		TakeChanges(fixture.Tracker);

		Assert.IsFalse(fixture.Tracker.UpdateIdentity(view, TestHost.Snapshot("new", version: 5)));

		Assert.IsEmpty(TakeChanges(fixture.Tracker));
		Assert.AreEqual(TestDocumentUris.Of("old"), fixture.Tracker.GetDocumentUri(view));
		Assert.AreSequenceEqual([TestDocumentUris.Of("old")], AttachedIds(fixture.Tracker));
	}

	[TestMethod]
	public void UpdateIdentity_KeepingTheDocumentKey_QueuesTheRenameOfTheAttachedDocument()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("a");

		DocumentSnapshot opened = TestHost.Snapshot("old");

		fixture.Register(view, opened);
		fixture.Tracker.UpdateIdentity(view, TestHost.Snapshot("new", version: 5, key: opened.DocumentKey));

		Assert.AreSequenceEqual(["Opened old", "Renamed new from old"], TakeChanges(fixture.Tracker));
		Assert.AreSequenceEqual([TestDocumentUris.Of("new")], AttachedIds(fixture.Tracker));
	}

	[TestMethod]
	public void UpdateIdentity_WithAnOlderSnapshotOfTheSameDocument_LeavesTheNewerRegistrationAlone()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("a");

		DocumentSnapshot opened = TestHost.Snapshot("old");

		fixture.Register(view, opened);

		Assert.IsTrue(fixture.Tracker.UpdateIdentity(view, TestHost.Snapshot("newest", version: 3, key: opened.DocumentKey)));
		Assert.IsFalse(fixture.Tracker.UpdateIdentity(view, TestHost.Snapshot("older", version: 2, key: opened.DocumentKey)));

		Assert.AreEqual(TestDocumentUris.Of("newest"), fixture.Tracker.GetDocumentUri(view));
		Assert.AreSequenceEqual([view], fixture.Tracker.GetPeers(TestDocumentUris.Of("newest"), sourceView: null));
		Assert.IsEmpty(fixture.Tracker.GetPeers(TestDocumentUris.Of("older"), sourceView: null));
	}

	[TestMethod]
	public void UpdateIdentity_ForAViewThatIsNotRegistered_ReportsThatNothingMoved()
	{
		var fixture = new TestHost();
		Assert.IsFalse(fixture.Tracker.UpdateIdentity(new FakeDocumentView("a"), TestHost.Snapshot("doc", version: 2)));
	}

	[TestMethod]
	public void IsBehind_AtTheCurrentLogicalVersion_ComparesTheSavedVersion_ButNeverCountsAnOlderLogicalVersion()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("a");

		fixture.Register(view, TestHost.Snapshot("doc", version: 5) with { SavedVersion = 4, IsDirty = true });

		Assert.IsTrue(fixture.Tracker.IsBehind(view, TestHost.Snapshot("doc", version: 5)));
		Assert.IsFalse(fixture.Tracker.IsBehind(view, TestHost.Snapshot("doc", version: 5) with { SavedVersion = 4, IsDirty = true }));
		Assert.IsFalse(fixture.Tracker.IsBehind(view, TestHost.Snapshot("doc", version: 3)));

		fixture.Tracker.RecordResult(view, synchronized: true, failure: null, snapshot: TestHost.Snapshot("doc", version: 5));

		Assert.IsFalse(fixture.Tracker.IsBehind(view, TestHost.Snapshot("doc", version: 5)));
	}

	[TestMethod]
	public void IsAhead_OnlyForALogicalVersionOlderThanTheRecordedOne()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("a");

		fixture.Register(view, TestHost.Snapshot("doc", version: 5));

		Assert.IsTrue(fixture.Tracker.IsAhead(view, TestHost.Snapshot("doc", version: 4)));
		Assert.IsFalse(fixture.Tracker.IsAhead(view, TestHost.Snapshot("doc", version: 5)));
		Assert.IsFalse(fixture.Tracker.IsAhead(view, TestHost.Snapshot("doc", version: 6)));
		Assert.IsFalse(fixture.Tracker.IsAhead(new FakeDocumentView("unregistered"), TestHost.Snapshot("doc", version: 1)));
	}

	// A rename leaves the name to a document that opens next, and a late snapshot of the first one names it too.
	[TestMethod]
	public void ASnapshotOfAnotherDocumentWithTheSameName_NeverMovesTheView()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("a");

		fixture.Register(view, TestHost.Snapshot("doc", version: 1));
		DocumentSnapshot other = TestHost.Snapshot("doc", version: 5, key: new DocumentKey(Guid.NewGuid()));

		Assert.IsFalse(fixture.Tracker.IsBehind(view, other));
		Assert.IsTrue(fixture.Tracker.IsAhead(view, other));
	}

	[TestMethod]
	public void RecordResult_KeepsTheRecordedVersionFromMovingBackwards()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("a");

		fixture.Register(view, TestHost.Snapshot("doc", version: 1));

		fixture.Tracker.RecordResult(view, synchronized: true, failure: null, snapshot: TestHost.Snapshot("doc", version: 5));
		fixture.Tracker.RecordResult(view, synchronized: true, failure: null, snapshot: TestHost.Snapshot("doc", version: 3));

		Assert.IsFalse(fixture.Tracker.IsBehind(view, TestHost.Snapshot("doc", version: 5)));
		Assert.IsTrue(fixture.Tracker.IsBehind(view, TestHost.Snapshot("doc", version: 6)));
	}

	[TestMethod]
	public void RecordResult_WithoutAFailure_KeepsTheLastKnownReason()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("a");
		var failure = new DocumentOperationFailure("code", "message");

		fixture.Register(view, TestHost.Snapshot("doc"));

		fixture.Tracker.RecordResult(view, synchronized: false, failure, snapshot: null);
		fixture.Tracker.RecordResult(view, synchronized: false, failure: null, snapshot: null);

		Assert.IsTrue(fixture.Tracker.TryGetUnsynchronized(view, out DocumentOperationFailure? recorded));
		Assert.AreSame(failure, recorded);
	}

	[TestMethod]
	public void RecordResult_WhenSynchronized_ClearsTheUnsynchronizedStateAndTheFailure()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("a");

		fixture.Register(view, TestHost.Snapshot("doc"));
		fixture.Tracker.RecordFailure(view, new DocumentOperationFailure("code", "message"));
		fixture.Tracker.RecordResult(view, synchronized: true, failure: null, snapshot: null);

		Assert.IsFalse(fixture.Tracker.IsMarkedUnsynchronized(view));
		Assert.IsFalse(fixture.Tracker.TryGetUnsynchronized(view, out _));
	}

	[TestMethod]
	public void RecordFailure_ForADetachedView_RecordsNothing()
	{
		var fixture = new TestHost();
		var view = new FakeDocumentView("a");

		fixture.Tracker.RecordFailure(view, new DocumentOperationFailure("code", "message"));

		Assert.IsFalse(fixture.Tracker.IsMarkedUnsynchronized(view));
		Assert.IsFalse(fixture.Tracker.Contains(view));
	}

	[TestMethod]
	public void Register_TwoViewsOfOneDocument_QueueOneOpen()
	{
		var fixture = new TestHost();
		DocumentSnapshot snapshot = TestHost.Snapshot("doc");

		fixture.Register(new FakeDocumentView("a"), snapshot);
		fixture.Register(new FakeDocumentView("b"), snapshot);

		Assert.AreSequenceEqual(["Opened doc"], TakeChanges(fixture.Tracker));
		Assert.AreSequenceEqual([TestDocumentUris.Of("doc")], AttachedIds(fixture.Tracker));
	}

	[TestMethod]
	public void Remove_OnlyTheLastViewOfADocument_QueuesItsClose()
	{
		var fixture = new TestHost();

		DocumentSnapshot snapshot = TestHost.Snapshot("doc");

		var first = new FakeDocumentView("a");
		var second = new FakeDocumentView("b");

		fixture.Register(first, snapshot);
		fixture.Register(second, snapshot);

		_ = TakeChanges(fixture.Tracker);

		fixture.Tracker.Remove(first);
		Assert.IsEmpty(TakeChanges(fixture.Tracker));

		fixture.Tracker.Remove(second);

		Assert.AreSequenceEqual(["Closed doc"], TakeChanges(fixture.Tracker));
		Assert.IsEmpty(AttachedIds(fixture.Tracker));
	}

	[TestMethod]
	public void ObserveSnapshot_QueuesAContentChangeForNewTextAndAMoveForANewId()
	{
		var fixture = new TestHost();
		DocumentSnapshot snapshot = TestSnapshots.Create("doc", "one", version: 1);

		fixture.Register(new FakeDocumentView("a"), snapshot);

		fixture.Tracker.ObserveSnapshot(TestSnapshots.Create(document: "doc", content: "two", version: 2, documentKey: snapshot.DocumentKey));
		fixture.Tracker.ObserveSnapshot(TestSnapshots.Create(document: "doc", content: "two", version: 3, documentKey: snapshot.DocumentKey));
		fixture.Tracker.ObserveSnapshot(TestSnapshots.Create(document: "moved", content: "two", version: 4, documentKey: snapshot.DocumentKey));

		Assert.AreSequenceEqual(["Opened doc", "ContentChanged doc", "Renamed moved from doc"], TakeChanges(fixture.Tracker));
		Assert.AreSequenceEqual([TestDocumentUris.Of("moved")], AttachedIds(fixture.Tracker));
	}

	[TestMethod]
	public void ObserveSnapshot_ANewerVersionWithAnotherFileFormatAndTheSameText_QueuesAContentChange()
	{
		var fixture = new TestHost();
		DocumentSnapshot snapshot = TestSnapshots.Create("doc", "one", version: 1);

		fixture.Register(new FakeDocumentView("a"), snapshot);

		fixture.Tracker.ObserveSnapshot(snapshot with { Version = 2, SavedVersion = 2, FileFormat = snapshot.FileFormat with { HasBom = true } });

		Assert.AreSequenceEqual(["Opened doc", "ContentChanged doc"], TakeChanges(fixture.Tracker));
	}

	[TestMethod]
	public void ObserveSnapshot_AVersionNoNewerThanTheTrackedOne_QueuesNothing()
	{
		var fixture = new TestHost();
		DocumentSnapshot snapshot = TestSnapshots.Create("doc", "one", version: 2);

		fixture.Register(new FakeDocumentView("a"), snapshot);
		_ = TakeChanges(fixture.Tracker);

		// An operation that finished late carries an older snapshot, which must not move the document back to its older text or id.
		fixture.Tracker.ObserveSnapshot(TestSnapshots.Create(document: "old", content: "zero", version: 1, documentKey: snapshot.DocumentKey));
		fixture.Tracker.ObserveSnapshot(TestSnapshots.Create(document: "doc", content: "other", version: 2, documentKey: snapshot.DocumentKey));

		Assert.IsEmpty(TakeChanges(fixture.Tracker));
		Assert.AreSequenceEqual([TestDocumentUris.Of("doc")], AttachedIds(fixture.Tracker));
	}

	[TestMethod]
	public void ObserveSnapshot_ADocumentWithoutAView_QueuesNothing()
	{
		var fixture = new TestHost();

		fixture.Tracker.ObserveSnapshot(TestSnapshots.Create("doc", "one", version: 1));

		Assert.IsFalse(fixture.Tracker.HasPendingChanges);
	}

	[TestMethod]
	public void ObserveWrite_AWriteThatMovesTheSavedVersion_QueuesASave()
	{
		var fixture = new TestHost();
		DocumentSnapshot dirty = TestSnapshots.Create("doc", "one", version: 2) with { SavedVersion = 1, IsDirty = true };

		fixture.Register(new FakeDocumentView("a"), dirty);
		_ = TakeChanges(fixture.Tracker);

		fixture.Tracker.ObserveWrite(dirty with { SavedVersion = 2, IsDirty = false }, forcedWrite: false);

		Assert.AreSequenceEqual(["Saved doc"], TakeChanges(fixture.Tracker));
		Assert.AreEqual(2, fixture.Tracker.GetAttachedDocuments().Single().SavedVersion);
	}

	[TestMethod]
	public void ObserveWrite_ASnapshotThatMovedTheTextAndTheSavedVersion_QueuesTheContentChangeThenTheSave()
	{
		var fixture = new TestHost();
		DocumentSnapshot opened = TestSnapshots.Create("doc", "one", version: 1);

		fixture.Register(new FakeDocumentView("a"), opened);
		_ = TakeChanges(fixture.Tracker);

		fixture.Tracker.ObserveWrite(
			TestSnapshots.Create(document: "doc", content: "two", version: 2, documentKey: opened.DocumentKey),
			forcedWrite: false
		);

		Assert.AreSequenceEqual(["ContentChanged doc", "Saved doc"], TakeChanges(fixture.Tracker));
	}

	[TestMethod]
	public void ObserveWrite_ASnapshotWhoseSavedVersionDidNotMove_QueuesAQuietSave()
	{
		var fixture = new TestHost();
		DocumentSnapshot clean = TestSnapshots.Create("doc", "one", version: 2);

		fixture.Register(new FakeDocumentView("a"), clean);
		_ = TakeChanges(fixture.Tracker);

		fixture.Tracker.ObserveWrite(clean, forcedWrite: false);

		Assert.AreSequenceEqual(["Quiet Saved doc"], TakeChanges(fixture.Tracker));
	}

	[TestMethod]
	public void ObserveWrite_AForcedWriteThatLeftTheSavedVersionAlone_QueuesASave()
	{
		var fixture = new TestHost();
		DocumentSnapshot clean = TestSnapshots.Create("doc", "one", version: 2);

		fixture.Register(new FakeDocumentView("a"), clean);
		_ = TakeChanges(fixture.Tracker);

		fixture.Tracker.ObserveWrite(clean, forcedWrite: true);

		Assert.AreSequenceEqual(["Saved doc"], TakeChanges(fixture.Tracker));
	}

	[TestMethod]
	public void ObserveWrite_TheFirstWriteOfAFileThatDidNotExist_QueuesASave()
	{
		var fixture = new TestHost();
		DocumentSnapshot created = TestSnapshots.Create("doc", string.Empty, version: 0);

		fixture.Register(new FakeDocumentView("a"), created);
		_ = TakeChanges(fixture.Tracker);

		fixture.Tracker.ObserveWrite(
			created with
			{
				OnDiskStamp = new FileStamp(Exists: true, Length: 0, LastWriteTimeUtc: DateTime.UtcNow, ContentHash: null),
			},

			forcedWrite: false
		);

		Assert.AreSequenceEqual(["Saved doc"], TakeChanges(fixture.Tracker));
	}

	[TestMethod]
	public void ObserveWrite_AWriteThatLeftUnsavedChanges_QueuesQuietSaves()
	{
		var fixture = new TestHost();
		DocumentSnapshot dirty = TestSnapshots.Create("doc", "one", version: 2) with { SavedVersion = 1, IsDirty = true };

		fixture.Register(new FakeDocumentView("a"), dirty);
		_ = TakeChanges(fixture.Tracker);

		// An edit that landed during the write leaves the file with older text than the document carries.
		fixture.Tracker.ObserveWrite(dirty with { SavedVersion = 1, IsDirty = true }, forcedWrite: true);
		fixture.Tracker.ObserveWrite(dirty with { SavedVersion = 2, IsDirty = true }, forcedWrite: false);

		Assert.AreSequenceEqual(["Quiet Saved doc", "Quiet Saved doc"], TakeChanges(fixture.Tracker));
	}

	[TestMethod]
	public void ObserveWrite_ASnapshotOlderThanTheTrackedOne_QueuesAQuietSave()
	{
		var fixture = new TestHost();
		DocumentSnapshot current = TestSnapshots.Create("doc", "two", version: 3) with { SavedVersion = 1, IsDirty = true };

		fixture.Register(new FakeDocumentView("a"), current);
		_ = TakeChanges(fixture.Tracker);

		fixture.Tracker.ObserveWrite(
			TestSnapshots.Create(document: "doc", content: "one", version: 2, documentKey: current.DocumentKey) with
			{
				SavedVersion = 2,
			},

			forcedWrite: true
		);

		Assert.AreSequenceEqual(["Quiet Saved doc"], TakeChanges(fixture.Tracker));
		Assert.AreEqual(3, fixture.Tracker.GetAttachedDocuments().Single().Version);
	}

	[TestMethod]
	public void ObserveWrite_ADocumentWithoutAView_QueuesNothing()
	{
		var fixture = new TestHost();

		fixture.Tracker.ObserveWrite(TestSnapshots.Create("doc", "one", version: 1), forcedWrite: true);

		Assert.IsFalse(fixture.Tracker.HasPendingChanges);
	}

	[TestMethod]
	public void Drain_QueuesTheCloseOfEveryAttachedDocument()
	{
		var fixture = new TestHost();

		fixture.Register(new FakeDocumentView("a"), TestHost.Snapshot("first"));
		fixture.Register(new FakeDocumentView("b"), TestHost.Snapshot("second"));

		_ = TakeChanges(fixture.Tracker);

		fixture.Tracker.Drain();

		Assert.AreSequenceEqual(["Closed first", "Closed second"], TakeChanges(fixture.Tracker).Order(StringComparer.Ordinal));
		Assert.IsEmpty(AttachedIds(fixture.Tracker));
	}

	// The fixtures name a document by a bare name, which is the name of its untitled URI.
	private static string NameOf(DocumentUri documentUri) => documentUri.ToString()["untitled:".Length..];

	private static DocumentUri[] AttachedIds(ViewTracker tracker) => [.. tracker.GetAttachedDocuments().Select(snapshot => snapshot.DocumentUri)];

	private static List<string> TakeChanges(ViewTracker tracker)
	{
		List<string> changes = [];

		while (tracker.TryTakeChange(out AttachedDocumentChangedEventArgs? change))
		{
			changes.Add(
				change.OldDocumentUri is null
					? $"{(change.IsQuietSave ? "Quiet " : string.Empty)}{change.Kind} {NameOf(change.Snapshot.DocumentUri)}"
					: $"{change.Kind} {NameOf(change.Snapshot.DocumentUri)} from {NameOf(change.OldDocumentUri!)}"
			);
		}

		return changes;
	}
}
