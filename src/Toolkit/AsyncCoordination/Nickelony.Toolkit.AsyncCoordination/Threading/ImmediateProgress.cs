namespace Nickelony.Toolkit.AsyncCoordination.Threading;

/// <summary>Reports progress by calling its handler on the thread that reports, before <see cref="Report"/> returns.</summary>
/// <typeparam name="T">The type of the report.</typeparam>
/// <remarks>
/// <para>
/// <see cref="Progress{T}"/> posts each report to the synchronization context that created it, and to the thread pool when
/// there is none, so two reports can arrive out of order and a report can arrive after the operation that made it has
/// ended. This type keeps the order and the timing of the calls, so a handler sees the reports in the order they were
/// made and a test reads the result as soon as the operation returns.
/// </para>
/// <para>
/// The handler runs on the reporting thread, so a handler that touches a UI element marshals itself, and an exception
/// that it throws reaches the code that reports. The order holds for the reports of one thread: reports from several
/// threads reach the handler at the same time, so a handler that several threads report to synchronizes itself.
/// </para>
/// </remarks>
public sealed class ImmediateProgress<T> : IProgress<T>
{
	private readonly Action<T> _handler;

	/// <summary>Creates a progress that passes every report to a handler.</summary>
	/// <param name="handler">The handler to call for each report.</param>
	/// <exception cref="ArgumentNullException"><paramref name="handler"/> is <see langword="null"/>.</exception>
	public ImmediateProgress(Action<T> handler)
	{
		ArgumentNullException.ThrowIfNull(handler);
		_handler = handler;
	}

	/// <inheritdoc/>
	public void Report(T value) => _handler(value);
}
