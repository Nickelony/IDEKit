using System.Collections.Concurrent;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Views.Tests;

// Owns a temporary directory with one document file, the store, and a coordinator whose dispatch
// shapes model the delegate contract: inline, deferred completion, throwing, and a dedicated
// single-threaded pump that runs actions on its own thread.
internal sealed class CoordinatorTestHost : IAsyncDisposable
{
	private static readonly DocumentOpenOptions s_openOptions = new()
	{
		NoBomEncodings = [TextEncoding.Utf8],
		NewFileFormat = TestSnapshots.FileFormat,
	};

	private readonly TemporaryDirectory _tempDirectory;
	private readonly BlockingCollection<(Action Action, TaskCompletionSource Completion)>? _pumpQueue;
	private readonly Thread? _pumpThread;

	private int _dispatchDepth;

	public CoordinatorTestHost(
		IDocumentFileSystem? fileSystem = null,
		DocumentStoreOptions? options = null,
		bool deferredDispatch = false,
		bool throwingDispatch = false,
		bool pumpDispatch = false,
		Func<Action, Task>? customDispatch = null,
		Func<IDocumentStore, IDocumentStore>? wrapStore = null
	)
	{
		_tempDirectory = new TemporaryDirectory();

		DirectoryPath = _tempDirectory.Path;
		DocumentPath = Path.Combine(DirectoryPath, "document.txt");

		File.WriteAllText(DocumentPath, "initial");
		Store = new DocumentStore(fileSystem ?? new LocalDocumentFileSystem(options?.DocumentIdentity.FileDefault), options);

		Func<Action, Task> dispatch;

		if (customDispatch is not null)
		{
			dispatch = customDispatch;
		}
		else if (throwingDispatch)
		{
			dispatch = RunThrowing;
		}
		else if (deferredDispatch)
		{
			dispatch = RunDeferred;
		}
		else if (pumpDispatch)
		{
			_pumpQueue = [];
			_pumpThread = new Thread(RunPump) { IsBackground = true, Name = "views-test-pump" };

			_pumpThread.Start();
			dispatch = RunOnPump;
		}
		else
		{
			dispatch = RunInline;
		}

		Dispatcher = new ScriptedUiDispatcher(dispatch, Posted.Add);
		Coordinator = new DocumentViewCoordinator(wrapStore?.Invoke(Store) ?? Store, Dispatcher);
		View = new FakeCoordinatorView(this);
	}

	/// <summary>The dispatcher the coordinator was constructed with.</summary>
	public IUiDispatcher Dispatcher { get; }

	public string DirectoryPath { get; }

	public string DocumentPath { get; }

	public int PumpThreadId { get; private set; }

	public DocumentStore Store { get; }

	public DocumentViewCoordinator Coordinator { get; }

	/// <summary>The actions the coordinator posted to the dispatcher, such as the rethrow of a handler fault.</summary>
	public List<Action> Posted { get; } = [];

	public FakeCoordinatorView View { get; }

	/// <summary>
	/// Whether the fixture's inline dispatcher faults before running an action, so tests can pin how the coordinator reports a delegate that violates
	/// the contract.
	/// </summary>
	public bool FailDispatch { get; set; }

	public bool IsInsideDispatch => _dispatchDepth > 0;

	public async Task<DocumentSnapshot> OpenViewAsync()
	{
		DocumentViewCoordinatorOpenResult result = await Coordinator.OpenWithViewAsync(DocumentPath, s_openOptions, View);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, result.Outcome);
		return result.Snapshot!;
	}

	// Discard acknowledges the views of a clean document, which returns NoChange without
	// touching the file. The failing refresh records the view as unsynchronized.
	public async Task MarkViewUnsynchronizedAsync(DocumentSnapshot snapshot)
	{
		View.FailRefresh = true;

		DocumentViewCoordinatorUnblockedResult<DocumentMutationResult> discard = await Coordinator.DiscardAsync(
			new DocumentDiscardRequest(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version))
		);

		View.FailRefresh = false;

		Assert.AreEqual(DocumentMutationOutcome.NoChange, discard.StoreResult.Outcome);
	}

	/// <summary>
	/// Starts an open of a competing view from the fixture view's delete-lease callback, which is the window between the coordinator's view capture
	/// and the store operation. The returned task completes when the attach finished; an operation that reached its store call always triggered it.
	/// </summary>
	public Task<DocumentViewCoordinatorOpenResult> AttachViewDuringDeleteLease(FakeCoordinatorView view)
	{
		TaskCompletionSource<DocumentViewCoordinatorOpenResult> attach = new(TaskCreationOptions.RunContinuationsAsynchronously);

		View.OnDeleteLeaseEntered = () =>
		{
			if (!attach.Task.IsCompleted)
				_ = AttachAsync();
		};

		return attach.Task;

		async Task AttachAsync()
		{
			try
			{
				attach.TrySetResult(await Coordinator.OpenWithViewAsync(DocumentPath, s_openOptions, view));
			}
			catch (Exception exception)
			{
				attach.TrySetException(exception);
			}
		}
	}

	public async ValueTask DisposeAsync()
	{
		try
		{
			await Coordinator.DisposeAsync();
		}
		catch (InvalidOperationException)
		{
			// A test may deliberately fault the dispatcher during teardown; the coordinator stays stopped
			// and the fixture still releases the store and the temporary directory.
		}

		await Store.DisposeAsync();

		if (_pumpQueue is not null)
		{
			_pumpQueue.CompleteAdding();
			_pumpThread!.Join();
			_pumpQueue.Dispose();
		}

		_tempDirectory.Dispose();
	}

	private Task RunInline(Action action)
	{
		ThrowIfDispatchFails();
		_dispatchDepth++;

		try
		{
			action();
		}
		finally
		{
			_dispatchDepth--;
		}

		return Task.CompletedTask;
	}

	// Completes asynchronously after running the action, which is the dispatcher shape the
	// constructor contract allows in addition to the inline one.
	private async Task RunDeferred(Action action)
	{
		ThrowIfDispatchFails();
		_dispatchDepth++;

		try
		{
			await Task.Yield();
			action();
		}
		finally
		{
			_dispatchDepth--;
		}
	}

	// Violates the delegate contract by faulting before the action runs; tests pin how the
	// coordinator reports that fault.
	private Task RunThrowing(Action action) => throw new InvalidOperationException("The dispatch delegate cannot run the action.");

	// Runs the action on the fixture's dedicated pump thread; the returned task completes after the
	// action ran, which is the shape a real single-threaded UI host provides.
	private Task RunOnPump(Action action)
	{
		TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
		_pumpQueue!.Add((action, completion));

		return completion.Task;
	}

	private void RunPump()
	{
		PumpThreadId = Environment.CurrentManagedThreadId;

		foreach ((Action action, TaskCompletionSource completion) in _pumpQueue!.GetConsumingEnumerable())
		{
			_dispatchDepth++;

			try
			{
				action();
			}
			finally
			{
				_dispatchDepth--;
				completion.TrySetResult();
			}
		}
	}

	private void ThrowIfDispatchFails()
	{
		if (FailDispatch)
			throw new InvalidOperationException("The dispatch delegate cannot run the action.");
	}
}
