namespace Nickelony.Toolkit.Undo;

/// <summary>Raises an event with each handler contained on its own.</summary>
/// <remarks>
/// A handler that throws neither reaches the caller of the operation, which changed its state before the event, nor hides the
/// event from the handlers after it.
/// </remarks>
internal static class UndoEventContainment
{
	internal static void Raise(EventHandler? handlers, object sender, Action<Exception> reportFault)
	{
		foreach (EventHandler handler in handlers?.GetInvocationList().Cast<EventHandler>() ?? [])
			_ = CallbackContainment.TryRun(() => handler(sender, EventArgs.Empty), reportFault);
	}

	internal static void Raise<TArgs>(EventHandler<TArgs>? handlers, object sender, TArgs args, Action<Exception> reportFault)
	{
		foreach (EventHandler<TArgs> handler in handlers?.GetInvocationList().Cast<EventHandler<TArgs>>() ?? [])
			_ = CallbackContainment.TryRun(() => handler(sender, args), reportFault);
	}
}
