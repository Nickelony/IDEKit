namespace Nickelony.Toolkit.AsyncCoordination.Threading;

/// <summary>Reports progress by posting its handler to an <see cref="IUiDispatcher"/>, so the handler runs on the UI thread.</summary>
/// <typeparam name="T">The type of the report.</typeparam>
/// <remarks>
/// <para>
/// A report is queued on the dispatcher and runs after <see cref="Report"/> returns, even when the caller is already on the
/// dispatcher thread, so the reporting code never waits for the handler. Reports keep their order on the dispatcher queue: the
/// handler sees the reports of one thread in the order that thread made them, which <see cref="Progress{T}"/> does not
/// promise. <see cref="ImmediateProgress{T}"/> is the variant that runs the handler on the reporting thread before
/// <see cref="Report"/> returns.
/// </para>
/// <para>
/// A handler that throws is not contained: the exception reaches the unhandled-exception path of the dispatcher, as for
/// <see cref="IUiDispatcher.Post"/>, and the code that reported never sees it. A report after the dispatcher shut down is
/// dropped as the dispatcher drops any posted work.
/// </para>
/// </remarks>
public sealed class DispatchedProgress<T> : IProgress<T>
{
	private readonly IUiDispatcher _dispatcher;
	private readonly Action<T> _handler;

	/// <summary>Creates a progress that posts every report to a dispatcher.</summary>
	/// <param name="dispatcher">The dispatcher whose thread runs the handler.</param>
	/// <param name="handler">The handler to call for each report, on the dispatcher thread.</param>
	/// <exception cref="ArgumentNullException"><paramref name="dispatcher"/> or <paramref name="handler"/> is <see langword="null"/>.</exception>
	public DispatchedProgress(IUiDispatcher dispatcher, Action<T> handler)
	{
		ArgumentNullException.ThrowIfNull(dispatcher);
		ArgumentNullException.ThrowIfNull(handler);

		_dispatcher = dispatcher;
		_handler = handler;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// A dispatcher that shut down may reject the post with an <see cref="OperationCanceledException"/> or an
	/// <see cref="InvalidOperationException"/>, which <see cref="IUiDispatcher"/> allows; the report is then dropped and the
	/// reporting code sees no exception.
	/// </remarks>
	public void Report(T value)
	{
		try
		{
			_dispatcher.Post(() => _handler(value));
		}
		catch (Exception exception) when (exception is OperationCanceledException or InvalidOperationException)
		{
			// The dispatcher shut down, which ends the work that the report belonged to.
		}
	}
}
