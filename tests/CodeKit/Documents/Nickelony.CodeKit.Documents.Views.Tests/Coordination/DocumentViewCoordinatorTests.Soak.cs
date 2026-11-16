using System.Diagnostics;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Views.Coordination;

namespace Nickelony.CodeKit.Documents.Views.Tests;

public sealed partial class DocumentViewCoordinatorTests
{
	// The soak runs several tasks at once against one coordinator, one store and one dispatcher thread, each task on a document and a
	// view of its own and all of them on a few shared paths. A task on its own document expects every operation to succeed and its view to
	// follow the document, because no other task touches them. tests/TestSupport/README.md describes the seed.
	private const int SoakTaskCount = 6;
	private const int SoakSharedPathCount = 4;
	private const int SoakStepsPerTask = 5000;

	private static readonly TimeSpan s_soakStepBudget = TimeSpan.FromSeconds(3);
	private static readonly TimeSpan s_soakHangBound = TimeSpan.FromSeconds(30);

	[TestMethod]
	[Timeout(90000, CooperativeCancellation = true)]
	public async Task Soak_ConcurrentOperationsOnOwnAndSharedDocuments_UpholdTheCoordinatorInvariants()
	{
		int seed = TestSoak.ReadSeed(TestContext);

		await using var fixture = new CoordinatorTestHost(pumpDispatch: true);
		string[] shared = [.. Enumerable.Range(0, SoakSharedPathCount).Select(index => Path.Combine(fixture.DirectoryPath, $"shared{index}.txt"))];

		var log = new RecordingSoakLog();
		var owned = new SoakOwnDocument[SoakTaskCount];
		var sharedViews = new FakeCoordinatorView[SoakTaskCount][];
		var clock = Stopwatch.StartNew();

		await TestSoak.RunAsync(
			taskCount: SoakTaskCount,

			body: async index =>
			{
				var random = new Random(HashCode.Combine(seed, index));

				var own = new SoakOwnDocument(
					new FakeCoordinatorView(fixture, $"own-{index}"),
					Path.Combine(fixture.DirectoryPath, $"own{index}-a.txt"),
					Path.Combine(fixture.DirectoryPath, $"own{index}-b.txt")
				);

				FakeCoordinatorView[] views = [new(fixture, $"shared-{index}-a"), new(fixture, $"shared-{index}-b")];

				owned[index] = own;
				sharedViews[index] = views;

				Dictionary<string, DocumentSnapshot> remembered = new(StringComparer.Ordinal);

				for (int step = 0; step < SoakStepsPerTask && clock.Elapsed < s_soakStepBudget; step++)
				{
					if (random.Next(3) == 0)
						await RunSoakOwnStepAsync(fixture, log, own, random, token: $"own{index}-{step}");
					else
						await RunSoakSharedStepAsync(fixture, log, shared, views, remembered, random, token: $"shared{index}-{step}");
				}
			},

			seed,
			hangBound: s_soakHangBound
		);

		TestContext.WriteLine($"Soak outcomes: {log.Summary}");

		foreach (SoakOwnDocument own in owned)
			VerifySoakOwnDocument(fixture, log, own);

		log.CheckTrackedDocuments(fixture.Coordinator.Documents, fixture.DirectoryPath);
		VerifySoakViews(fixture, log, [.. sharedViews.SelectMany(views => views), .. owned.Select(own => own.View)]);

		await fixture.Coordinator.StopAsync().WaitAsync(s_soakHangBound, TestContext.CancellationToken);

		foreach (FakeCoordinatorView view in sharedViews.SelectMany(views => views).Concat(owned.Select(own => own.View)))
		{
			if (view.DocumentUri is not null || view.ApplySubscriberCount != 0)
				log.Violate($"The view {view.ViewId} is still attached after the stop.");
		}

		if (fixture.Coordinator.AttachedDocuments.Count != 0)
			log.Violate("The coordinator still lists attached documents after the stop.");

		log.AssertNoViolations(seed);
	}

	private static async Task RunSoakOwnStepAsync(CoordinatorTestHost fixture, RecordingSoakLog log, SoakOwnDocument own, Random random, string token)
	{
		DocumentViewCoordinator coordinator = fixture.Coordinator;

		if (!own.Attached)
		{
			DocumentViewCoordinatorOpenResult opened = await coordinator.OpenWithViewAsync(own.Path, s_openOptions, own.View);

			log.Record("OpenWithView", opened.Outcome, opened.Failure);
			log.Observe(opened.Snapshot);

			Expect(log, opened.Outcome == DocumentViewCoordinatorOpenOutcome.Opened, $"{own.Path} was not opened with its view ({opened.Outcome}).");

			Expect(
				log,
				own.View.Text == own.Logical,
				$"The view of {own.Path} opened with '{own.View.Text}' where the document holds '{own.Logical}'."
			);

			own.Attached = true;
			own.Tracked = true;

			return;
		}

		if (!coordinator.Documents.TryGetSnapshot(TestDocumentUris.Of(own.Path), out DocumentSnapshot? snapshot))
		{
			log.Violate($"{own.Path} vanished from the store, and no other task touches it.");

			own.Attached = false;
			own.Tracked = false;

			return;
		}

		switch (random.Next(8))
		{
			case 0:
			case 1:
				await ReplaceOwnAsync(coordinator, log, own, snapshot, token);
				break;

			case 2:
				await CommitOwnAsync(coordinator, log, own, snapshot);
				break;

			case 3:
				await ReloadOwnAsync(coordinator, log, own, snapshot);
				break;

			case 4:
				await DiscardOwnAsync(coordinator, log, own, snapshot);
				break;

			case 5:
				await RenameOwnAsync(coordinator, log, own, snapshot);
				break;

			case 6:
				await DeleteOwnAsync(coordinator, log, own, snapshot);
				break;

			default:
				await DetachOwnAsync(fixture, log, own);
				break;
		}
	}

	private static async Task ReplaceOwnAsync(
		DocumentViewCoordinator coordinator,
		RecordingSoakLog log,
		SoakOwnDocument own,
		DocumentSnapshot snapshot,
		string token
	)
	{
		var replace = new DocumentReplaceRequest(snapshot.Identity, token, snapshot.FileFormat);
		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await coordinator.ReplaceAsync(replace);

		ExpectSynchronized(log, "Replace", replaced.ViewSynchronization);

		if (replaced.StoreResult is { } mutation)
		{
			log.RecordReplacement(snapshot.Identity, mutation);
			Expect(log, mutation.Outcome == DocumentMutationOutcome.Changed, $"The replacement of {own.Path} ended {mutation.Outcome}.");
		}

		own.Logical = token;
		Expect(log, own.View.Text == token, $"The view of {own.Path} shows '{own.View.Text}' after the replacement to '{token}'.");
	}

	private static async Task CommitOwnAsync(
		DocumentViewCoordinator coordinator,
		RecordingSoakLog log,
		SoakOwnDocument own,
		DocumentSnapshot snapshot
	)
	{
		if (!snapshot.IsDirty)
			return;

		DocumentViewCoordinatorDocumentResult<DocumentCommitResult> committed = await coordinator.CommitAsync(
			new DocumentCommitRequest(snapshot.Identity, snapshot.OnDiskStamp)
		);

		ExpectSynchronized(log, "Commit", committed.ViewSynchronization);

		if (committed.StoreResult is { } commit)
		{
			log.Record("Commit", commit.Outcome, commit.Failure);
			log.Observe(commit.Snapshot);
			Expect(log, commit.Outcome == DocumentCommitOutcome.Committed, $"The commit of {own.Path} ended {commit.Outcome}.");
		}

		own.Disk = own.Logical;
	}

	private static async Task ReloadOwnAsync(
		DocumentViewCoordinator coordinator,
		RecordingSoakLog log,
		SoakOwnDocument own,
		DocumentSnapshot snapshot
	)
	{
		if (own.Disk is null)
			return;

		DocumentViewCoordinatorDocumentResult<DocumentReloadResult> reloaded = await coordinator.ReloadAsync(
			new DocumentReloadRequest(snapshot.Identity)
		);

		ExpectSynchronized(log, "Reload", reloaded.ViewSynchronization);

		if (reloaded.StoreResult is { } reload)
		{
			log.Record("Reload", reload.Outcome, reload.Failure);
			log.Observe(reload.Snapshot);
			Expect(log, reload.Outcome == DocumentReloadOutcome.Unchanged, $"The reload of {own.Path} ended {reload.Outcome}.");
		}
	}

	private static async Task DiscardOwnAsync(
		DocumentViewCoordinator coordinator,
		RecordingSoakLog log,
		SoakOwnDocument own,
		DocumentSnapshot snapshot
	)
	{
		DocumentViewCoordinatorUnblockedResult<DocumentMutationResult> discarded = await coordinator.DiscardAsync(
			new DocumentDiscardRequest(snapshot.Identity)
		);

		ExpectSynchronized(log, "Discard", discarded.ViewSynchronization);
		log.Record("Discard", discarded.StoreResult.Outcome);
		log.Observe(discarded.StoreResult.Snapshot);
		Expect(log, discarded.StoreResult.Applied, $"The discard of {own.Path} ended {discarded.StoreResult.Outcome}.");
		own.Logical = own.Disk ?? string.Empty;

		Expect(
			log,
			own.View.Text == own.Logical,
			$"The view of {own.Path} shows '{own.View.Text}' after the discard ({discarded.StoreResult.Outcome}, store '{discarded.StoreResult.Snapshot?.Content}', dirty {discarded.StoreResult.Snapshot?.IsDirty}) to '{own.Logical}'."
		);
	}

	private static async Task RenameOwnAsync(
		DocumentViewCoordinator coordinator,
		RecordingSoakLog log,
		SoakOwnDocument own,
		DocumentSnapshot snapshot
	)
	{
		if (own.Disk is null)
			return;

		DocumentViewCoordinatorUnblockedResult<DocumentRenameResult> renamed = await coordinator.RenameAsync(
			new DocumentRenameRequest(snapshot.Identity, snapshot.OnDiskStamp, own.OtherPath)
		);

		ExpectSynchronized(log, "Rename", renamed.ViewSynchronization);
		log.Record("Rename", renamed.StoreResult.Outcome, renamed.StoreResult.Failure);
		log.Observe(renamed.StoreResult.Snapshot);

		Expect(log, renamed.StoreResult.Outcome == DocumentRenameOutcome.Renamed, $"The rename of {own.Path} ended {renamed.StoreResult.Outcome}.");

		own.SwapPath();
		Expect(log, own.View.DocumentUri?.LocalPath == own.Path, $"The view follows the document to '{own.View.DocumentUri}', not to '{own.Path}'.");
	}

	private static async Task DeleteOwnAsync(
		DocumentViewCoordinator coordinator,
		RecordingSoakLog log,
		SoakOwnDocument own,
		DocumentSnapshot snapshot
	)
	{
		if (own.Disk is null)
			return;

		DocumentViewCoordinatorDocumentResult<DocumentDeleteResult> deleted = await coordinator.DeleteAsync(
			new DocumentDeleteRequest(snapshot.Identity, snapshot.OnDiskStamp)
		);

		ExpectSynchronized(log, "Delete", deleted.ViewSynchronization);

		if (deleted.StoreResult is { } delete)
		{
			log.Record("Delete", delete.Outcome, delete.Failure);
			log.Observe(delete.Snapshot);
			Expect(log, delete.Outcome == DocumentDeleteOutcome.Deleted, $"The delete of {own.Path} ended {delete.Outcome}.");
		}

		own.Attached = false;
		own.Tracked = false;
		own.Disk = null;
		own.Logical = string.Empty;

		Expect(log, own.View.DocumentUri is null, $"The view of {own.Path} is still attached to '{own.View.DocumentUri}' after the delete.");
	}

	private static async Task DetachOwnAsync(CoordinatorTestHost fixture, RecordingSoakLog log, SoakOwnDocument own)
	{
		fixture.Coordinator.DetachView(own.View);

		// A detach unsubscribes the view and leaves it bound to its document, so the host closes it on the dispatcher thread.
		await fixture.Dispatcher.InvokeAsync(() => own.View.CloseAsync().Completed());
		own.Attached = false;
		Expect(log, own.View.ApplySubscriberCount == 0, $"The view of {own.Path} is still subscribed after the detach.");
	}

	/// <summary>
	/// Runs one operation on a shared path through one of the task's views. A third of the operations use the snapshot
	/// the task saw earlier, so stale identities race with fresh ones.
	/// </summary>
	private static async Task RunSoakSharedStepAsync(
		CoordinatorTestHost fixture,
		RecordingSoakLog log,
		string[] shared,
		FakeCoordinatorView[] views,
		Dictionary<string, DocumentSnapshot> remembered,
		Random random,
		string token
	)
	{
		DocumentViewCoordinator coordinator = fixture.Coordinator;
		string path = shared[random.Next(shared.Length)];

		coordinator.Documents.TryGetSnapshot(TestDocumentUris.Of(path), out DocumentSnapshot? current);
		remembered.TryGetValue(path, out DocumentSnapshot? earlier);

		DocumentSnapshot? basis = earlier is not null && random.Next(3) == 0 ? earlier : current ?? earlier;

		if (basis is null || random.Next(6) == 0)
		{
			FakeCoordinatorView view = views[random.Next(views.Length)];
			DocumentViewCoordinatorOpenResult opened = await coordinator.OpenWithViewAsync(path, s_openOptions, view);

			log.Record("OpenWithView", opened.Outcome, opened.Failure);
			log.Observe(opened.Snapshot);
			Remember(remembered, path, opened.Snapshot);

			return;
		}

		string destination = shared[random.Next(shared.Length)];
		DocumentRequestIdentity identity = basis.Identity;

		if (random.Next(4) == 0)
			await Task.Yield();

		int action = random.Next(10);

		// A document without a file has nothing to reload, and its reload reports the missing file.
		if (!basis.ExistsOnDisk && action == 6)
			action = 0;

		switch (action)
		{
			case 0:
			case 1:
			case 2:
				DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await coordinator.ReplaceAsync(
					new DocumentReplaceRequest(identity, token, basis.FileFormat)
				);

				ExpectSynchronized(log, "Replace", replaced.ViewSynchronization);

				if (replaced.StoreResult is { } mutation)
				{
					log.RecordReplacement(identity, mutation);
					Remember(remembered, path, mutation.Snapshot);
				}

				break;

			case 3:
				DocumentViewCoordinatorDocumentResult<DocumentCommitResult> committed = await coordinator.CommitAsync(
					new DocumentCommitRequest(identity, basis.OnDiskStamp)
				);

				ExpectSynchronized(log, "Commit", committed.ViewSynchronization);

				if (committed.StoreResult is { } commit)
				{
					log.Record("Commit", commit.Outcome, commit.Failure);
					log.Observe(commit.Snapshot);
					Remember(remembered, path, commit.Snapshot);
				}

				break;

			case 4:
				DocumentViewCoordinatorUnblockedResult<DocumentSaveAsResult> savedAs = await coordinator.SaveAsAsync(
					new DocumentSaveAsRequest(identity, basis.OnDiskStamp, destination)
				);

				ExpectSynchronized(log, "SaveAs", savedAs.ViewSynchronization);
				log.Record("SaveAs", savedAs.StoreResult.Outcome, savedAs.StoreResult.Failure);
				log.Observe(savedAs.StoreResult.Snapshot);
				Remember(remembered, destination, savedAs.StoreResult.Snapshot);
				break;

			case 5:
				DocumentViewCoordinatorUnblockedResult<DocumentRenameResult> renamed = await coordinator.RenameAsync(
					new DocumentRenameRequest(identity, basis.OnDiskStamp, destination)
				);

				ExpectSynchronized(log, "Rename", renamed.ViewSynchronization);
				log.Record("Rename", renamed.StoreResult.Outcome, renamed.StoreResult.Failure);
				log.Observe(renamed.StoreResult.Snapshot);
				Remember(remembered, destination, renamed.StoreResult.Snapshot);
				break;

			case 6:
				DocumentViewCoordinatorDocumentResult<DocumentReloadResult> reloaded = await coordinator.ReloadAsync(
					new DocumentReloadRequest(identity)
				);

				ExpectSynchronized(log, "Reload", reloaded.ViewSynchronization);

				if (reloaded.StoreResult is { } reload)
				{
					log.Record("Reload", reload.Outcome, reload.Failure);
					log.Observe(reload.Snapshot);
					Remember(remembered, path, reload.Snapshot);
				}

				break;

			case 7:
				DocumentViewCoordinatorUnblockedResult<DocumentMutationResult> discarded = await coordinator.DiscardAsync(
					new DocumentDiscardRequest(identity)
				);

				ExpectSynchronized(log, "Discard", discarded.ViewSynchronization);
				log.Record("Discard", discarded.StoreResult.Outcome);
				log.Observe(discarded.StoreResult.Snapshot);
				Remember(remembered, path, discarded.StoreResult.Snapshot);
				break;

			case 8:
				DocumentViewCoordinatorDocumentResult<DocumentDeleteResult> deleted = await coordinator.DeleteAsync(
					new DocumentDeleteRequest(identity, basis.OnDiskStamp)
				);

				ExpectSynchronized(log, "Delete", deleted.ViewSynchronization);

				if (deleted.StoreResult is { } delete)
				{
					log.Record("Delete", delete.Outcome, delete.Failure);
					log.Observe(delete.Snapshot);
				}

				break;

			default:
				FakeCoordinatorView detached = views[random.Next(views.Length)];

				coordinator.DetachView(detached);
				await fixture.Dispatcher.InvokeAsync(() => detached.CloseAsync().Completed());
				break;
		}
	}

	private static void Remember(Dictionary<string, DocumentSnapshot> remembered, string path, DocumentSnapshot? snapshot)
	{
		if (snapshot is not null)
			remembered[path] = snapshot;
	}

	private static void Expect(RecordingSoakLog log, bool condition, string message)
	{
		if (!condition)
			log.Violate(message);
	}

	/// <summary>
	/// Checks that no view blocked an operation or failed to follow it. The soak's views never hold unsaved edits
	/// and never fail, so each operation reports its views as synchronized.
	/// </summary>
	private static void ExpectSynchronized(RecordingSoakLog log, string operation, DocumentViewSynchronizationResult synchronization)
	{
		log.Record($"{operation}.Views", synchronization.Outcome);

		if (synchronization.Outcome != DocumentViewSynchronizationOutcome.Synchronized)
		{
			log.Violate(
				$"{operation} reported its views as {synchronization.Outcome}: {string.Join(", ", synchronization.Issues.Select(issue => issue.ViewId))}."
			);
		}
	}

	/// <summary>Checks that a document and a view only their task touched ended as the task left them.</summary>
	private static void VerifySoakOwnDocument(CoordinatorTestHost fixture, RecordingSoakLog log, SoakOwnDocument own)
	{
		bool tracked = fixture.Coordinator.Documents.TryGetSnapshot(TestDocumentUris.Of(own.Path), out DocumentSnapshot? snapshot);

		if (tracked != own.Tracked)
		{
			log.Violate($"{own.Path} is {(tracked ? "tracked" : "not tracked")} but its task left it {(own.Tracked ? "open" : "closed")}.");
			return;
		}

		if (snapshot is not null && (snapshot.Content != own.Logical || (own.Attached && own.View.Text != own.Logical)))
		{
			log.Violate(
				$"{own.Path} holds '{snapshot.Content}' and its view '{own.View.Text}' where its task left '{own.Logical}', so an edit is lost."
			);
		}

		string? onDisk = File.Exists(own.Path) ? File.ReadAllText(own.Path) : null;

		if (onDisk != own.Disk)
			log.Violate($"The file {own.Path} holds '{onDisk}' where its task left '{own.Disk}'.");
	}

	/// <summary>
	/// Checks every view against the store once the tasks have finished: an attached view follows a tracked document,
	/// holds its text and is subscribed once, a detached view is subscribed never, and the coordinator lists exactly
	/// the documents the views are attached to.
	/// </summary>
	private static void VerifySoakViews(CoordinatorTestHost fixture, RecordingSoakLog log, FakeCoordinatorView[] views)
	{
		HashSet<string> attachedIds = new(StringComparer.OrdinalIgnoreCase);

		foreach (FakeCoordinatorView view in views)
		{
			if (view.DocumentUri is null)
			{
				if (view.ApplySubscriberCount != 0)
					log.Violate($"The detached view {view.ViewId} is still subscribed.");

				continue;
			}

			attachedIds.Add(view.DocumentUri.LocalPath!);

			if (view.ApplySubscriberCount != 1)
				log.Violate($"The attached view {view.ViewId} has {view.ApplySubscriberCount} subscriptions.");

			if (!fixture.Coordinator.Documents.TryGetSnapshot(view.DocumentUri, out DocumentSnapshot? snapshot))
				log.Violate($"The view {view.ViewId} is attached to {view.DocumentUri}, which the store no longer tracks.");
			else if (view.Text != snapshot.Content)
				log.Violate($"The view {view.ViewId} shows '{view.Text}' where the document {view.DocumentUri} holds '{snapshot.Content}'.");
		}

		HashSet<string> listedIds = new(
			fixture.Coordinator.AttachedDocuments.Select(snapshot => snapshot.DocumentUri.LocalPath!),
			StringComparer.OrdinalIgnoreCase
		);

		if (!attachedIds.SetEquals(listedIds))
		{
			log.Violate(
				$"The coordinator lists the attached documents [{string.Join(", ", listedIds.Order())}] where the views are attached to [{string.Join(", ", attachedIds.Order())}]."
			);
		}
	}

	/// <summary>
	/// A document and a view that one task alone opens, edits, saves, reloads, renames between two paths,
	/// deletes and detaches.
	/// </summary>
	private sealed class SoakOwnDocument(FakeCoordinatorView view, string first, string second)
	{
		public FakeCoordinatorView View { get; } = view;

		public string Path { get; private set; } = first;

		public string OtherPath { get; private set; } = second;

		/// <summary>Whether the task left the view attached to the document.</summary>
		public bool Attached { get; set; }

		/// <summary>
		/// Whether the store tracks the document, which a detached view leaves open with its unsaved text.
		/// </summary>
		public bool Tracked { get; set; }

		/// <summary>The text the store holds for the document.</summary>
		public string Logical { get; set; } = string.Empty;

		/// <summary>The text of the file, or <see langword="null"/> when the document has none.</summary>
		public string? Disk { get; set; }

		public void SwapPath() => (Path, OtherPath) = (OtherPath, Path);
	}
}
