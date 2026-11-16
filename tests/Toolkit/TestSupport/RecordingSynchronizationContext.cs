namespace Nickelony.Toolkit.Testing;

/// <summary>
/// A synchronization context that queues a post for the test to run, so a test states when work reaches
/// the owner thread.
/// </summary>
/// <remarks>
/// A sent call runs inline on the calling thread, and the context counts it.
/// </remarks>
internal sealed class RecordingSynchronizationContext : SynchronizationContext
{
	private readonly List<Action> _posted = [];

	private int _sentCount;

	/// <summary>The number of sent calls, which run inline on the sending thread.</summary>
	public int SentCount => Volatile.Read(ref _sentCount);

	/// <summary>The exception a post throws, or <see langword="null"/> to queue the post.</summary>
	public Exception? PostFault { get; set; }

	/// <summary>The number of posts that wait for the test to run them.</summary>
	public int PostedCount
	{
		get
		{
			lock (_posted)
				return _posted.Count;
		}
	}

	public override void Post(SendOrPostCallback d, object? state)
	{
		if (PostFault is { } fault)
			throw fault;

		lock (_posted)
			_posted.Add(() => d(state));
	}

	public override void Send(SendOrPostCallback d, object? state)
	{
		Interlocked.Increment(ref _sentCount);
		d(state);
	}

	/// <summary>Runs the queued posts on the calling thread, in order.</summary>
	public void RunPosted()
	{
		Action[] posts;

		lock (_posted)
		{
			posts = [.. _posted];
			_posted.Clear();
		}

		foreach (Action post in posts)
			post();
	}
}
