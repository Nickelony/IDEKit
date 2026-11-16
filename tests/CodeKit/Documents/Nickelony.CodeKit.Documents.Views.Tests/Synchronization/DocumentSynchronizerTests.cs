using System.Collections.Concurrent;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.CodeKit.Documents.Views.Synchronization;
using Nickelony.CodeKit.LanguageFeatures.Synchronization;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Views.Tests;

[TestClass]
public sealed class DocumentSynchronizerTests
{
	private static readonly DocumentOpenOptions s_openOptions = new()
	{
		NoBomEncodings = [TextEncoding.Utf8],
		NewFileFormat = TestSnapshots.FileFormat,
	};

	[TestMethod]
	public async Task ClosingTheFirstOfTwoViews_KeepsTheTargetDocumentOpen()
	{
		await using var host = new TestHost();
		using DocumentSynchronizer synchronizer = host.Synchronize();

		FakeDocumentView first = await host.AttachAsync("a.lua");
		FakeDocumentView second = await host.AttachAsync("a.lua");

		host.Coordinator.DetachView(first);
		Assert.AreSequenceEqual(["open a.lua: text"], host.Target.Calls);

		host.Coordinator.DetachView(second);
		Assert.AreSequenceEqual(["open a.lua: text", "close a.lua"], host.Target.Calls);
	}

	[TestMethod]
	public async Task AMovedFile_IsRenamedOnTheTarget()
	{
		await using var host = new TestHost();
		using DocumentSynchronizer synchronizer = host.Synchronize();

		FakeDocumentView view = await host.AttachAsync("a.lua");
		await host.RenameAsync("a.lua", "b.lua");
		host.Coordinator.DetachView(view);

		Assert.AreSequenceEqual(["open a.lua: text", "rename a.lua to b.lua: text", "close b.lua"], host.Target.Calls);
	}

	[TestMethod]
	public async Task AnUntitledDocumentSavedAsAFile_IsRenamedOnTheTargetWithItsTextAndItsNewVersion()
	{
		await using var host = new TestHost();
		using DocumentSynchronizer synchronizer = host.Synchronize();

		var view = new FakeDocumentView("view 1");
		DocumentViewCoordinatorOpenResult created = await host.Coordinator.CreateUntitledWithViewAsync("typed", s_openOptions, view);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, created.Outcome);

		DocumentSnapshot untitled = created.Snapshot!;

		DocumentViewCoordinatorUnblockedResult<DocumentSaveAsResult> saved = await host.Coordinator.SaveAsAsync(
			new DocumentSaveAsRequest(untitled.Identity, untitled.OnDiskStamp, host.PathOf("saved.lua"))
		);

		Assert.AreEqual(DocumentSaveAsOutcome.SavedAs, saved.StoreResult.Outcome);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, saved.ViewSynchronization.Outcome);

		DocumentSnapshot file = saved.StoreResult.Snapshot!;

		Assert.AreEqual(untitled.DocumentKey, file.DocumentKey);
		Assert.AreEqual(untitled.DocumentKey, view.LastIdentityChange?.OldDocumentKey);
		Assert.AreEqual("untitled:Untitled-1", view.LastIdentityChange?.OldDocumentUri.ToString());
		Assert.AreEqual(file.DocumentUri.ToString(), view.LastIdentityChange?.Snapshot.DocumentUri.ToString());

		host.Coordinator.DetachView(view);

		Assert.AreSequenceEqual(
			["open untitled:Untitled-1: typed", "rename untitled:Untitled-1 to saved.lua: typed", "close saved.lua"],
			host.Target.Calls
		);

		Assert.AreEqual(untitled.Version, host.Target.Versions[0]);
		Assert.AreEqual(file.Version, host.Target.Versions[1]);
		Assert.IsGreaterThan(untitled.Version, file.Version);
		Assert.AreEqual("typed", File.ReadAllText(host.PathOf("saved.lua")));
	}

	[TestMethod]
	public async Task AnUntitledDocumentTheIncludeRuleExcludes_ReachesTheTargetOnlyOnceItIsSavedAsAFile()
	{
		await using var host = new TestHost();
		using DocumentSynchronizer synchronizer = host.Synchronize(documentUri => documentUri.IsFile);

		var view = new FakeDocumentView("view 1");
		DocumentViewCoordinatorOpenResult created = await host.Coordinator.CreateUntitledWithViewAsync("typed", s_openOptions, view);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, created.Outcome);
		Assert.IsEmpty(host.Target.Calls);

		DocumentSnapshot untitled = created.Snapshot!;

		await host.Coordinator.SaveAsAsync(new DocumentSaveAsRequest(untitled.Identity, untitled.OnDiskStamp, host.PathOf("saved.lua")));

		host.Coordinator.DetachView(view);

		Assert.AreSequenceEqual(["open saved.lua: typed", "close saved.lua"], host.Target.Calls);
	}

	[TestMethod]
	public async Task AMoveToAnExcludedId_ClosesTheDocument_AndAMoveBackOpensIt()
	{
		await using var host = new TestHost();
		using DocumentSynchronizer synchronizer = host.Synchronize(IsLua);

		await host.AttachAsync("a.lua");

		await host.RenameAsync("a.lua", "a.txt");
		await host.RenameAsync("a.txt", "c.lua");

		Assert.AreSequenceEqual(["open a.lua: text", "close a.lua", "open c.lua: text"], host.Target.Calls);
	}

	[TestMethod]
	public async Task AnExcludedDocument_NeverReachesTheTarget()
	{
		await using var host = new TestHost();
		using DocumentSynchronizer synchronizer = host.Synchronize(IsLua);

		FakeDocumentView view = await host.AttachAsync("notes.txt");
		await host.ReplaceAsync("notes.txt", "edited");
		host.Coordinator.DetachView(view);

		Assert.IsEmpty(host.Target.Calls);
	}

	[TestMethod]
	public async Task AnAppliedReplacement_UpdatesTheTarget()
	{
		await using var host = new TestHost();
		using DocumentSynchronizer synchronizer = host.Synchronize();

		await host.AttachAsync("a.lua");
		await host.ReplaceAsync("a.lua", "edited");

		Assert.AreSequenceEqual(["open a.lua: text", "update a.lua: edited"], host.Target.Calls);
	}

	[TestMethod]
	public async Task EachOpenUpdateAndRename_PassesTheStoreVersionOfTheText()
	{
		await using var host = new TestHost();
		using DocumentSynchronizer synchronizer = host.Synchronize();

		FakeDocumentView view = await host.AttachAsync("a.lua");
		long opened = host.Snapshot("a.lua").Version;

		await host.ReplaceAsync("a.lua", "edited");
		long edited = host.Snapshot("a.lua").Version;

		await host.RenameAsync("a.lua", "b.lua");
		long renamed = host.Snapshot("b.lua").Version;

		host.Coordinator.DetachView(view);

		Assert.AreSequenceEqual(["open a.lua: text", "update a.lua: edited", "rename a.lua to b.lua: edited", "close b.lua"], host.Target.Calls);
		Assert.AreSequenceEqual([opened, edited, renamed], host.Target.Versions);
		Assert.IsTrue(opened < edited && edited < renamed);
	}

	[TestMethod]
	public async Task AReplacementThatChangesOnlyTheFileFormat_RestatesTheStoreVersionOnTheTarget()
	{
		await using var host = new TestHost();
		using DocumentSynchronizer synchronizer = host.Synchronize();

		await host.AttachAsync("a.lua");
		DocumentSnapshot opened = host.Snapshot("a.lua");

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await host.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(opened.Identity, opened.Content, opened.FileFormat with { HasBom = !opened.FileFormat.HasBom })
		);

		Assert.IsNotNull(replaced.StoreResult);
		Assert.AreEqual(DocumentMutationOutcome.Changed, replaced.StoreResult.Outcome);

		// The text is the same, so the target keeps it, and the new version names that text for an edit the target answers with.
		long current = host.Snapshot("a.lua").Version;

		Assert.IsTrue(current > opened.Version);
		Assert.AreSequenceEqual(["open a.lua: text", "update a.lua: text"], host.Target.Calls);
		Assert.AreSequenceEqual<long?>([opened.Version, current], host.Target.Versions);
	}

	[TestMethod]
	public async Task ACommitOfEditedText_UpdatesTheTargetThenSavesIt()
	{
		await using var host = new TestHost();
		using DocumentSynchronizer synchronizer = host.Synchronize();

		await host.AttachAsync("a.lua");
		await host.ReplaceAsync("a.lua", "edited");
		await host.CommitAsync("a.lua");

		Assert.AreSequenceEqual(["open a.lua: text", "update a.lua: edited", "save a.lua"], host.Target.Calls);
	}

	[TestMethod]
	public async Task ACommitOfACleanDocument_SavesNothing()
	{
		await using var host = new TestHost();
		using DocumentSynchronizer synchronizer = host.Synchronize();

		await host.AttachAsync("a.lua");
		await host.CommitAsync("a.lua");

		Assert.AreSequenceEqual(["open a.lua: text"], host.Target.Calls);
	}

	[TestMethod]
	public async Task ASecondCommitOfTheSameText_SavesOnce()
	{
		await using var host = new TestHost();
		using DocumentSynchronizer synchronizer = host.Synchronize();

		await host.AttachAsync("a.lua");
		await host.ReplaceAsync("a.lua", "edited");
		await host.CommitAsync("a.lua");
		await host.CommitAsync("a.lua");

		Assert.AreSequenceEqual(["open a.lua: text", "update a.lua: edited", "save a.lua"], host.Target.Calls);
	}

	[TestMethod]
	public async Task EachCommitAfterAnEdit_SavesTheNewText()
	{
		await using var host = new TestHost();
		using DocumentSynchronizer synchronizer = host.Synchronize();

		await host.AttachAsync("a.lua");
		await host.ReplaceAsync("a.lua", "first");
		await host.CommitAsync("a.lua");
		await host.ReplaceAsync("a.lua", "second");
		await host.CommitAsync("a.lua");

		Assert.AreSequenceEqual(["open a.lua: text", "update a.lua: first", "save a.lua", "update a.lua: second", "save a.lua"], host.Target.Calls);
	}

	[TestMethod]
	public async Task ASaveOfAnExcludedDocument_NeverReachesTheTarget()
	{
		await using var host = new TestHost();
		using DocumentSynchronizer synchronizer = host.Synchronize(IsLua);

		await host.AttachAsync("notes.txt");
		await host.ReplaceAsync("notes.txt", "edited");
		await host.CommitAsync("notes.txt");

		Assert.IsEmpty(host.Target.Calls);
	}

	[TestMethod]
	public async Task ASaveAfterARename_NamesTheNewId()
	{
		await using var host = new TestHost();
		using DocumentSynchronizer synchronizer = host.Synchronize();

		await host.AttachAsync("a.lua");
		await host.ReplaceAsync("a.lua", "edited");
		await host.RenameAsync("a.lua", "b.lua");
		await host.CommitAsync("b.lua");

		Assert.AreSequenceEqual(["open a.lua: text", "update a.lua: edited", "rename a.lua to b.lua: edited", "save b.lua"], host.Target.Calls);
	}

	[TestMethod]
	public async Task AThrowingTarget_CostsASecondSynchronizerNoSave()
	{
		await using var host = new TestHost();
		using var failing = new DocumentSynchronizer(host.Coordinator, new ThrowingSynchronizationTarget());

		using DocumentSynchronizer synchronizer = host.Synchronize();

		await host.AttachAsync("a.lua");
		await host.ReplaceAsync("a.lua", "edited");
		await host.CommitAsync("a.lua");

		Assert.AreSequenceEqual(["open a.lua: text", "update a.lua: edited", "save a.lua"], host.Target.Calls);
	}

	[TestMethod]
	public async Task ADelete_ClosesTheDocument()
	{
		await using var host = new TestHost();
		using DocumentSynchronizer synchronizer = host.Synchronize();

		await host.AttachAsync("a.lua");
		DocumentSnapshot snapshot = host.Snapshot("a.lua");

		DocumentViewCoordinatorDocumentResult<DocumentDeleteResult> deleted = await host.Coordinator.DeleteAsync(
			new DocumentDeleteRequest(snapshot.Identity, snapshot.OnDiskStamp)
		);

		Assert.AreEqual(DocumentDeleteOutcome.Deleted, deleted.StoreResult?.Outcome);
		Assert.AreSequenceEqual(["open a.lua: text", "close a.lua"], host.Target.Calls);
	}

	[TestMethod]
	public async Task AStop_ClosesTheDocumentsOnTheTarget()
	{
		await using var host = new TestHost();
		using DocumentSynchronizer synchronizer = host.Synchronize();

		await host.AttachAsync("a.lua");
		await host.Coordinator.StopAsync();

		Assert.AreSequenceEqual(["open a.lua: text", "close a.lua"], host.Target.Calls);
	}

	[TestMethod]
	public async Task Dispose_ClosesEveryOpenedDocument_AndIgnoresLaterChanges()
	{
		await using var host = new TestHost();
		DocumentSynchronizer synchronizer = host.Synchronize();

		await host.AttachAsync("a.lua");
		await host.AttachAsync("b.lua");

		host.Target.Calls.Clear();

		synchronizer.Dispose();
		Assert.AreSequenceEqual(["close a.lua", "close b.lua"], host.Target.Calls.Order(StringComparer.Ordinal));

		host.Target.Calls.Clear();
		await host.ReplaceAsync("a.lua", "edited");
		synchronizer.Dispose();

		Assert.IsEmpty(host.Target.Calls);
	}

	[TestMethod]
	public async Task TheConstructor_OpensTheDocumentsAttachedBeforeIt()
	{
		await using var host = new TestHost();

		await host.AttachAsync("a.lua");
		await host.ReplaceAsync("a.lua", "edited");

		using DocumentSynchronizer synchronizer = host.Synchronize();

		Assert.AreSequenceEqual(["open a.lua: edited"], host.Target.Calls);
	}

	[TestMethod]
	public async Task AnOpenRaisedAfterTheConstructorReadTheDocument_OpensItOnce()
	{
		await using var host = new TestHost(queued: true);
		File.WriteAllText(host.PathOf("a.lua"), "text");

		Task<DocumentViewCoordinatorOpenResult> open = host.Coordinator.OpenWithViewAsync(
			host.PathOf("a.lua"),
			s_openOptions,
			new FakeDocumentView()
		);

		// The attach registers the view in one dispatched action and raises the open in a later one, so the constructor runs between them.
		await host.RunUntilAsync(() => host.Coordinator.AttachedDocuments.Count == 1);
		using DocumentSynchronizer synchronizer = host.Synchronize();
		await host.RunUntilAsync(() => open.IsCompleted);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, (await open).Outcome);
		Assert.AreSequenceEqual(["open a.lua: text"], host.Target.Calls);
	}

	[TestMethod]
	public async Task AThrowingTarget_CostsASecondSynchronizerNoCall()
	{
		await using var host = new TestHost();
		using var failing = new DocumentSynchronizer(host.Coordinator, new ThrowingSynchronizationTarget());

		using DocumentSynchronizer synchronizer = host.Synchronize();

		FakeDocumentView view = await host.AttachAsync("a.lua");
		await host.ReplaceAsync("a.lua", "edited");
		host.Coordinator.DetachView(view);

		Assert.AreSequenceEqual(["open a.lua: text", "update a.lua: edited", "close a.lua"], host.Target.Calls);
	}

	[TestMethod]
	public async Task AReplacementBetweenTheStoreOpenAndTheRegistration_ReachesTheTargetAfterTheOpen()
	{
		await using var host = new TestHost(queued: true);
		File.WriteAllText(host.PathOf("a.lua"), "text");
		using DocumentSynchronizer synchronizer = host.Synchronize();

		Task<DocumentViewCoordinatorOpenResult> open = host.Coordinator.OpenWithViewAsync(
			host.PathOf("a.lua"),
			s_openOptions,
			new FakeDocumentView()
		);

		// The rejection check runs first; the registration is queued once the store opened the document, and the replacement lands before it.
		Assert.IsTrue(host.RunOne());
		await TestPolling.UntilAsync(() => host.QueuedCount == 1, TimeSpan.FromSeconds(10));

		DocumentSnapshot snapshot = host.Snapshot("a.lua");
		Task replace = host.Coordinator.ReplaceAsync(new DocumentReplaceRequest(snapshot.Identity, "edited", snapshot.FileFormat));

		await host.RunUntilAsync(() => open.IsCompleted && replace.IsCompleted);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, (await open).Outcome);
		Assert.AreSequenceEqual(["open a.lua: text", "update a.lua: edited"], host.Target.Calls);
	}

	[TestMethod]
	public async Task Constructor_NullArguments_Throw()
	{
		await using var host = new TestHost();

		Assert.ThrowsExactly<ArgumentNullException>(() => new DocumentSynchronizer(null!, host.Target));
		Assert.ThrowsExactly<ArgumentNullException>(() => new DocumentSynchronizer(host.Coordinator, null!));
	}

	private static bool IsLua(DocumentUri documentUri) => documentUri.ToString().EndsWith(".lua", StringComparison.OrdinalIgnoreCase);

	private sealed class ThrowingSynchronizationTarget : IDocumentSynchronizationTarget
	{
		public void OpenDocument(DocumentUri documentUri, string documentText, long? documentVersion = null) =>
			throw new InvalidOperationException("The target is down.");

		public void UpdateDocument(DocumentUri documentUri, string documentText, long? documentVersion = null) =>
			throw new InvalidOperationException("The target is down.");

		public void RenameDocument(DocumentUri oldDocumentUri, DocumentUri newDocumentUri, string documentText, long? documentVersion = null) =>
			throw new InvalidOperationException("The target is down.");

		public void CloseDocument(DocumentUri documentUri) => throw new InvalidOperationException("The target is down.");

		public void SaveDocument(DocumentUri documentUri) => throw new InvalidOperationException("The target is down.");
	}

	private sealed class TestHost : IAsyncDisposable
	{
		private readonly TemporaryDirectory _directory = new();
		private readonly ConcurrentQueue<(Action Action, TaskCompletionSource Completion)>? _queue;

		private int _viewCount;

		// A queued host holds each dispatched action until RunUntilAsync runs it; another host runs it inline.
		internal TestHost(bool queued = false)
		{
			_queue = queued ? new() : null;

			Store = new DocumentStore(new LocalDocumentFileSystem());
			Coordinator = new DocumentViewCoordinator(Store, new ScriptedUiDispatcher(queued ? Enqueue : RunInline));
		}

		internal DocumentStore Store { get; }

		internal DocumentViewCoordinator Coordinator { get; }

		internal RecordingSynchronizationTarget Target { get; } = new();

		internal string PathOf(string name) => _directory.GetFilePath(name);

		internal DocumentSynchronizer Synchronize(Func<DocumentUri, bool>? includes = null) => new(Coordinator, Target, includes);

		internal DocumentSnapshot Snapshot(string name)
		{
			return Store.TryGetSnapshot(TestDocumentUris.Of(PathOf(name)), out DocumentSnapshot? snapshot)
				? snapshot
				: throw new AssertFailedException($"{name} is not open.");
		}

		// Attaches a new view to a file, which the first call writes with the text "text".
		internal async Task<FakeDocumentView> AttachAsync(string name)
		{
			string path = PathOf(name);

			if (!File.Exists(path))
				File.WriteAllText(path, "text");

			var view = new FakeDocumentView($"view {++_viewCount}");
			DocumentViewCoordinatorOpenResult opened = await Coordinator.OpenWithViewAsync(path, s_openOptions, view);

			Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, opened.Outcome);
			return view;
		}

		internal async Task ReplaceAsync(string name, string text)
		{
			DocumentSnapshot snapshot = Snapshot(name);

			DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await Coordinator.ReplaceAsync(
				new DocumentReplaceRequest(snapshot.Identity, text, snapshot.FileFormat)
			);

			Assert.IsNotNull(replaced.StoreResult);
			Assert.AreEqual(DocumentMutationOutcome.Changed, replaced.StoreResult.Outcome);
		}

		internal async Task CommitAsync(string name)
		{
			DocumentSnapshot snapshot = Snapshot(name);

			DocumentViewCoordinatorDocumentResult<DocumentCommitResult> committed = await Coordinator.CommitAsync(
				new DocumentCommitRequest(snapshot.Identity, snapshot.OnDiskStamp)
			);

			Assert.AreEqual(DocumentCommitOutcome.Committed, committed.StoreResult?.Outcome);
		}

		internal async Task RenameAsync(string name, string newName)
		{
			DocumentSnapshot snapshot = Snapshot(name);

			DocumentViewCoordinatorUnblockedResult<DocumentRenameResult> renamed = await Coordinator.RenameAsync(
				new DocumentRenameRequest(snapshot.Identity, snapshot.OnDiskStamp, PathOf(newName))
			);

			Assert.AreEqual(DocumentRenameOutcome.Renamed, renamed.StoreResult.Outcome);
		}

		internal int QueuedCount => _queue?.Count ?? 0;

		// Runs the oldest queued action, and reports whether one was queued.
		internal bool RunOne()
		{
			if (_queue?.TryDequeue(out (Action Action, TaskCompletionSource Completion) entry) != true)
				return false;

			try
			{
				entry.Action();
				entry.Completion.SetResult();
			}
			catch (Exception exception)
			{
				entry.Completion.SetException(exception);
			}

			return true;
		}

		internal async Task RunUntilAsync(Func<bool> condition)
		{
			using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));

			while (!condition())
			{
				if (!RunOne())
					await Task.Delay(1, timeout.Token);
			}
		}

		public async ValueTask DisposeAsync()
		{
			Task stop = Coordinator.StopAsync();

			if (_queue is not null)
				await RunUntilAsync(() => stop.IsCompleted);

			await stop;
			await Store.DisposeAsync();

			_directory.Dispose();
		}

		private static Task RunInline(Action action)
		{
			action();
			return Task.CompletedTask;
		}

		private Task Enqueue(Action action)
		{
			var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			_queue?.Enqueue((action, completion));

			return completion.Task;
		}
	}
}
