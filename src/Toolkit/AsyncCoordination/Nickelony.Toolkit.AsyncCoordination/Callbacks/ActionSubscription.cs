namespace Nickelony.Toolkit.AsyncCoordination.Callbacks;

/// <summary>
/// Turns an unsubscribe action into a single-shot <see cref="IDisposable"/> so an event subscription can be detached
/// with a <c>using</c> or a stored handle.
/// </summary>
/// <remarks>
/// Disposing runs the action once, on the first call from any thread,
/// and later calls do nothing. An exception of the action propagates to that first call, and the action
/// does not run again.
/// </remarks>
public sealed class ActionSubscription : IDisposable
{
	private Action? _unsubscribe;

	/// <summary>Creates a subscription that runs <paramref name="unsubscribe"/> when it is disposed.</summary>
	/// <param name="unsubscribe">The action that detaches the handlers.</param>
	/// <exception cref="ArgumentNullException"><paramref name="unsubscribe"/> is <see langword="null"/>.</exception>
	public ActionSubscription(Action unsubscribe)
	{
		ArgumentNullException.ThrowIfNull(unsubscribe);
		_unsubscribe = unsubscribe;
	}

	/// <inheritdoc/>
	public void Dispose() => Interlocked.Exchange(ref _unsubscribe, null)?.Invoke();
}
