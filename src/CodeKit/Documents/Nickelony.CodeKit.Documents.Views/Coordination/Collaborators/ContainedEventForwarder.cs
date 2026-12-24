using System.Runtime.ExceptionServices;

namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>
/// Raises the events of the coordinator, so a handler that throws costs no other handler an event and no operation its
/// outcome.
/// </summary>
/// <remarks>
/// The fault of a handler is posted to the dispatcher and rethrown there, where the toolkit's unhandled-exception handler
/// sees it; a dispatcher that rejects the post or runs it inline drops it.
/// </remarks>
/// <param name="sender">The coordinator, which each handler receives as the sender.</param>
/// <param name="post">Queues an action on the dispatcher without waiting for it.</param>
internal sealed class ContainedEventForwarder(object sender, Action<Action> post)
{
	/// <summary>Calls each handler on its own, on the calling thread.</summary>
	/// <param name="handlers">The handlers of the event, or <see langword="null"/> when it has none.</param>
	/// <param name="args">What the event tells.</param>
	internal void Raise<TEventArgs>(EventHandler<TEventArgs>? handlers, TEventArgs args)
	{
		foreach (Delegate handler in handlers?.GetInvocationList() ?? [])
		{
			try
			{
				((EventHandler<TEventArgs>)handler)(sender, args);
			}
			catch (Exception exception)
			{
				Surface(ExceptionDispatchInfo.Capture(exception));
			}
		}
	}

	private void Surface(ExceptionDispatchInfo fault)
	{
		try
		{
			post(fault.Throw);
		}
		catch
		{
			// A dispatcher that is shutting down rejects the post, and one that runs it inline throws the fault back here; the operation keeps its
			// outcome either way.
		}
	}
}
