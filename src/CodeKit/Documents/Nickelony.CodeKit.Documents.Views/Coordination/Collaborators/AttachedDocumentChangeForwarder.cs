namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>
/// Raises the attached-document changes the view tracker queued, on the dispatcher and in the order the tracker
/// queued them.
/// </summary>
/// <remarks>
/// One raise runs at a time. A raise that starts while another runs, such as one from a handler
/// that calls the coordinator, leaves its changes to the running one, which takes changes until the queue is empty.
/// </remarks>
internal sealed class AttachedDocumentChangeForwarder
{
	private readonly object _syncRoot;
	private readonly ViewTracker _views;
	private readonly ViewDispatcher _dispatch;
	private readonly ContainedEventForwarder _events;
	private readonly Func<AttachedDocumentChangedEventArgs, EventHandler<AttachedDocumentChangedEventArgs>?> _readHandlers;

	private bool _isRaising;

	/// <param name="syncRoot">The coordinator's lock, which the tracker queues its changes under.</param>
	/// <param name="views">The tracker that queues the changes.</param>
	/// <param name="dispatch">The dispatch that runs actions on the coordinator's dispatcher.</param>
	/// <param name="events">The forwarder that calls the handlers.</param>
	/// <param name="readHandlers">Reads the coordinator's current handlers of a change.</param>
	internal AttachedDocumentChangeForwarder(
		object syncRoot,
		ViewTracker views,
		ViewDispatcher dispatch,
		ContainedEventForwarder events,
		Func<AttachedDocumentChangedEventArgs, EventHandler<AttachedDocumentChangedEventArgs>?> readHandlers
	)
	{
		_syncRoot = syncRoot;
		_views = views;
		_dispatch = dispatch;
		_events = events;
		_readHandlers = readHandlers;
	}

	/// <summary>
	/// Raises the queued changes through the dispatcher, which is not invoked when the queue is empty.
	/// </summary>
	internal Task RaisePendingAsync() => _views.HasPendingChanges ? _dispatch.InvokeAsync(RaisePending) : Task.CompletedTask;

	private void RaisePending()
	{
		lock (_syncRoot)
		{
			if (_isRaising)
				return;

			_isRaising = true;
		}

		bool ended = false;

		try
		{
			while (true)
			{
				AttachedDocumentChangedEventArgs? change;

				// The empty check and the end of the raise share one critical section, so a change queued after the check finds no raise running.
				lock (_syncRoot)
				{
					if (!_views.TryTakeChange(out change))
					{
						_isRaising = false;
						ended = true;

						return;
					}
				}

				_events.Raise(_readHandlers(change), change);
			}
		}
		finally
		{
			// A raise that ended early, such as on a fault of the tracker, frees the next raise; one that emptied the queue released it already.
			if (!ended)
			{
				lock (_syncRoot)
					_isRaising = false;
			}
		}
	}
}
