using System.Runtime.ExceptionServices;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.AsyncCoordination.Teardown;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Tests;

/// <summary>
/// The lock, the tracker, the stop gate and the operation gate of a store, wired the way
/// the store wires them, for the tests of one collaborator.
/// </summary>
internal class StoreTestHost
{
	private static readonly string s_documentsRoot = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "store-test-host"));

	internal StoreTestHost(LocalPathComparisonPolicy? pathComparison = null)
		: this(new DocumentIdentityPolicy { DefaultPathComparison = pathComparison ?? LocalPathComparisonPolicy.CaseSensitive }) { }

	internal StoreTestHost(DocumentIdentityPolicy identityPolicy)
	{
		Options = new DocumentStoreOptions { IdentityPolicy = identityPolicy };
		Tracker = new DocumentTracker(SyncRoot, Options);
		Gate = new StopGate<OperationLease>(SyncRoot);
		OperationGate = new OperationGate(SyncRoot, Tracker, stopGate: Gate, owner: this);
	}

	internal object SyncRoot { get; } = new();

	internal DocumentStoreOptions Options { get; }

	internal DocumentTracker Tracker { get; }

	internal StopGate<OperationLease> Gate { get; }

	internal OperationGate OperationGate { get; }

	/// <summary>
	/// The path of a document that a test names, below a fixed folder unless the name is a fully qualified
	/// path already.
	/// </summary>
	/// <param name="name">A document name or a fully qualified path.</param>
	internal static string DocumentPathOf(string name) => Path.IsPathFullyQualified(name) ? name : Path.Combine(s_documentsRoot, name);

	/// <summary>Starts tracking a document, the way an open does.</summary>
	/// <param name="documentId">The name of the document, or its normalized path.</param>
	/// <param name="onDiskStamp">The stamp the store tracks for the file; a missing file when omitted.</param>
	internal LogicalDocument AddDocument(string documentId, FileStamp? onDiskStamp = null)
	{
		string path = DocumentPathOf(documentId);

		var document = new LogicalDocument(
			SyncRoot,
			documentKey: new DocumentKey(Guid.NewGuid()),
			documentUri: TestDocumentUris.Of(path),
			displayName: path,
			content: "content",
			fileFormat: TestSnapshots.FileFormat,
			onDiskStamp: onDiskStamp ?? FileStamp.Missing,
			noBomEncodings: [TextEncoding.Utf8]
		);

		lock (SyncRoot)
			Tracker.AddDocument(TestDocumentUris.Of(path), document);

		return document;
	}

	/// <summary>
	/// Starts tracking a document that has no file, the way a store does for a new untitled document.
	/// </summary>
	/// <param name="name">The untitled name, such as <c>Untitled-1</c>.</param>
	internal LogicalDocument AddUntitledDocument(string name = "Untitled-1")
	{
		var documentUri = DocumentUri.Untitled(name);

		var document = new LogicalDocument(
			SyncRoot,
			documentKey: new DocumentKey(Guid.NewGuid()),
			documentUri,
			displayName: name,
			content: "content",
			fileFormat: TestSnapshots.FileFormat,
			onDiskStamp: FileStamp.Missing,
			noBomEncodings: [TextEncoding.Utf8]
		);

		lock (SyncRoot)
			Tracker.AddDocument(documentUri, document);

		return document;
	}

	/// <summary>
	/// Replaces the logical content of a tracked document under the store lock, as an edit of a view does.
	/// </summary>
	internal void Edit(LogicalDocument document, string content)
	{
		lock (SyncRoot)
			document.ReplaceContent(content, document.FileFormat);
	}

	/// <summary>Runs a step under the store lock, as the store does.</summary>
	internal TResult Locked<TResult>(Func<DocumentTracker, TResult> step)
	{
		lock (SyncRoot)
			return step(Tracker);
	}

	/// <summary>Runs a step under the store lock, as the store does.</summary>
	internal void Locked(Action<DocumentTracker> step)
	{
		lock (SyncRoot)
			step(Tracker);
	}

	/// <summary>
	/// Begins the stop, as the store's disposal does, and returns the operations the stop would wait for.
	/// </summary>
	internal IReadOnlyList<OperationLease> Stop() => BeginStop().Join();

	/// <summary>Starts the stop on a thread of its own, which takes the store's lock the way disposal does.</summary>
	/// <remarks>
	/// The thread does not carry the mark of an operation the test admitted, because a stop requested
	/// from inside an operation throws.
	/// </remarks>
	internal PendingStop BeginStop() => new(SyncRoot, Gate);

	/// <summary>A stop running on a thread of its own.</summary>
	internal sealed class PendingStop
	{
		private readonly Thread _thread;

		private IReadOnlyList<OperationLease> _operations = [];
		private Exception? _failure;

		internal PendingStop(object syncRoot, StopGate<OperationLease> gate)
		{
			using (ExecutionContext.SuppressFlow())
			{
				_thread = new Thread(() =>
				{
					try
					{
						lock (syncRoot)
						{
							gate.TryStop(
								operations =>
								{
									_operations = operations;
									return Task.CompletedTask;
								},

								out _
							);
						}
					}
					catch (Exception exception)
					{
						_failure = exception;
					}
				});

				_thread.Start();
			}
		}

		/// <summary>
		/// Indicates whether the thread is blocked, which for a stop that has not entered the lock means it waits
		/// for the lock.
		/// </summary>
		internal bool IsBlocked => (_thread.ThreadState & ThreadState.WaitSleepJoin) != 0;

		/// <summary>
		/// Waits for the stop and returns the operations it would wait for, or rethrows the failure of its thread.
		/// </summary>
		internal IReadOnlyList<OperationLease> Join()
		{
			_thread.Join();

			if (_failure is not null)
				ExceptionDispatchInfo.Capture(_failure).Throw();

			return _operations;
		}
	}
}
