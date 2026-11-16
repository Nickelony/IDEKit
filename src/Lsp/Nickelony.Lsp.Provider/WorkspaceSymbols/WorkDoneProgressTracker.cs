namespace Nickelony.Lsp.Provider;

/// <summary>
/// Tracks the units of work that a language server reports with <c>$/progress</c> and has not ended yet.
/// </summary>
/// <remarks>
/// <para>
/// A report that begins a unit of work opens its token, and a report that ends
/// the unit closes it. The tracker is working while a token is open, and waiters complete when the last token closes
/// or <see cref="Reset"/> runs, which a lost connection calls because its tokens never end.
/// </para>
/// <para>
/// The members are safe to call from any thread, and waiters complete on a thread of the pool.
/// </para>
/// </remarks>
internal sealed class WorkDoneProgressTracker
{
	private readonly object _gate = new();
	private readonly HashSet<string> _open = new(StringComparer.Ordinal);

	private TaskCompletionSource? _idle;

	/// <summary>Whether a unit of work has begun and not ended.</summary>
	internal bool IsWorking
	{
		get
		{
			lock (_gate)
				return _open.Count > 0;
		}
	}

	/// <summary>Records one report.</summary>
	/// <param name="progress">The report, whose begin opens its token and whose end closes it.</param>
	internal void Observe(WorkDoneProgress progress)
	{
		TaskCompletionSource? completed = null;

		lock (_gate)
		{
			switch (progress.Kind)
			{
				case WorkDoneProgressKind.Begin:
					_open.Add(progress.Token);
					break;

				case WorkDoneProgressKind.End:
					if (_open.Remove(progress.Token) && _open.Count == 0)
						completed = TakeIdle();

					break;
			}
		}

		completed?.TrySetResult();
	}

	/// <summary>Closes every token, as a connection that ended does.</summary>
	internal void Reset()
	{
		TaskCompletionSource? completed;

		lock (_gate)
		{
			_open.Clear();
			completed = TakeIdle();
		}

		completed?.TrySetResult();
	}

	/// <summary>Waits until no unit of work is open.</summary>
	/// <param name="cancellationToken">A token that can cancel the wait.</param>
	/// <returns>A task that completes at once while the tracker is idle.</returns>
	internal Task WaitUntilIdleAsync(CancellationToken cancellationToken)
	{
		Task wait;

		lock (_gate)
		{
			if (_open.Count == 0)
				return Task.CompletedTask;

			_idle ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			wait = _idle.Task;
		}

		return wait.WaitAsync(cancellationToken);
	}

	private TaskCompletionSource? TakeIdle()
	{
		TaskCompletionSource? idle = _idle;
		_idle = null;

		return idle;
	}
}
