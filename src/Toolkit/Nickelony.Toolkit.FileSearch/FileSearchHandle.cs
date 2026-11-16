using System.Threading.Channels;

namespace Nickelony.Toolkit.FileSearch;

/// <summary>
/// A search of a folder that runs on a thread of the pool: the files with a match as it finds them, its totals so far,
/// and how it ended.
/// </summary>
/// <remarks>
/// <see cref="Files"/> hands each file to the code that enumerates it, so a host that enumerates on its UI
/// thread receives the files there, in the order of the walk, and none after the enumeration ends. The enumeration ends
/// when the search does, and throws the exception that ended the search.
/// </remarks>
public sealed class FileSearchHandle
{
	private readonly Channel<FileSearchFileResult> _files = Channel.CreateUnbounded<FileSearchFileResult>(
		new UnboundedChannelOptions { SingleReader = true, SingleWriter = true }
	);

	private readonly object _progressGate = new();

	private FileSearchProgress _progress;

	internal FileSearchHandle(Func<FileSearchHandle, FileSearchResult> search)
	{
		var completion = new TaskCompletionSource<FileSearchResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		Completion = completion.Task;

		// A host that only enumerates Files sees a failure there, so the fault of the task is observed and raises no unobserved-exception event.
		_ = Completion.ContinueWith(
			continuationFunction: static task => _ = task.Exception,
			cancellationToken: CancellationToken.None,
			continuationOptions: TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
			scheduler: TaskScheduler.Default
		);

		_ = Task.Run(() => Run(search, completion));
	}

	/// <summary>The files with a match, in the order of the walk, as the search finishes reading them.</summary>
	/// <remarks>
	/// The sequence can be enumerated once. Cancel the search with the token passed
	/// to <see cref="FileSearchOperations.StartSearch(string, FileSearchQuery, FileSearchOptions, CancellationToken)"/>;
	/// the token of <c>WithCancellation</c> only stops the enumeration, and the search goes on until it ends.
	/// </remarks>
	public IAsyncEnumerable<FileSearchFileResult> Files => _files.Reader.ReadAllAsync();

	/// <summary>The totals of the search so far, which a host reads at any moment to show its progress.</summary>
	public FileSearchProgress Progress
	{
		get
		{
			lock (_progressGate)
				return _progress;
		}
	}

	/// <summary>The task that completes with the totals and the truncation when the search ends.</summary>
	/// <remarks>
	/// The task is canceled when the token of the search is, and faulted when the search fails.
	/// Every file is in <see cref="Files"/> by the time the task completes.
	/// </remarks>
	public Task<FileSearchResult> Completion { get; }

	internal void Add(FileSearchFileResult file) => _files.Writer.TryWrite(file);

	internal void Update(FileSearchProgress progress)
	{
		lock (_progressGate)
			_progress = progress;
	}

	private void Run(Func<FileSearchHandle, FileSearchResult> search, TaskCompletionSource<FileSearchResult> completion)
	{
		try
		{
			FileSearchResult result = search(this);

			Update(result.Progress);

			_files.Writer.TryComplete();
			completion.TrySetResult(result);
		}
		catch (OperationCanceledException exception)
		{
			_files.Writer.TryComplete(exception);
			completion.TrySetCanceled(exception.CancellationToken);
		}
		catch (Exception exception)
		{
			_files.Writer.TryComplete(exception);
			completion.TrySetException(exception);
		}
	}
}
