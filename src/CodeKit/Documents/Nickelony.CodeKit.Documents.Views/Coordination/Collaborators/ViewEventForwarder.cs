namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>
/// The per-registration
/// forwarder that passes a view's <see cref="IDocumentView.ApplyRequested"/> event and, for a view that publishes,
/// its <see cref="IDocumentPublishingView.Edited"/> event on to the coordinator.
/// </summary>
/// <remarks>
/// Delegate equality compares the target and the method, so every registration owns a distinct
/// <see cref="Handler"/> delegate and the multicast <c>-=</c> removes exactly the entry that registration added.
/// A shared method-group handler cannot be told apart: <c>-=</c> drops the last matching entry, so when the same view
/// is detached and re-attached while an earlier attach is still adding its handler, one attach's undo could strip
/// the other's live handler. The forwarder keeps every add matched to its own removal.
/// </remarks>
internal sealed class ViewEventForwarder
{
	private readonly EventHandler<ApplyRequestedEventArgs> _onApplyRequested;
	private readonly EventHandler? _onEdited;

	/// <param name="onApplyRequested">The handler that receives every apply request the forwarder passes on.</param>
	/// <param name="onEdited">
	/// The handler that receives every edit notice the forwarder passes on, or <see langword="null"/> for none.
	/// </param>
	internal ViewEventForwarder(EventHandler<ApplyRequestedEventArgs> onApplyRequested, EventHandler? onEdited = null)
	{
		_onApplyRequested = onApplyRequested;
		_onEdited = onEdited;

		Handler = ForwardApplyRequested;
		EditedHandler = ForwardEdited;
	}

	/// <summary>The delegate that is added to and removed from the view's apply event.</summary>
	internal EventHandler<ApplyRequestedEventArgs> Handler { get; }

	/// <summary>The delegate that is added to and removed from the edit event of a publishing view.</summary>
	internal EventHandler EditedHandler { get; }

	/// <summary>Subscribes the forwarder to the events of a view.</summary>
	/// <param name="view">The view to follow.</param>
	/// <remarks>
	/// An accessor that throws leaves no subscription behind: the add that already took effect is taken back.
	/// </remarks>
	internal void Subscribe(IDocumentView view)
	{
		if (view is IDocumentPublishingView publishingView && _onEdited is not null)
			publishingView.Edited += EditedHandler;

		try
		{
			view.ApplyRequested += Handler;
		}
		catch
		{
			try
			{
				Unsubscribe(view);
			}
			catch (Exception)
			{
				// The add that failed is the fault to report, and a view whose accessor throws has no subscription to take back.
			}

			throw;
		}
	}

	/// <summary>Removes the forwarder from the events of a view.</summary>
	/// <param name="view">The view that was followed.</param>
	/// <remarks>
	/// A view whose edit accessor throws still loses its apply subscription, and the fault reaches the caller.
	/// </remarks>
	internal void Unsubscribe(IDocumentView view)
	{
		try
		{
			if (view is IDocumentPublishingView publishingView && _onEdited is not null)
				publishingView.Edited -= EditedHandler;
		}
		finally
		{
			view.ApplyRequested -= Handler;
		}
	}

	private void ForwardApplyRequested(object? sender, ApplyRequestedEventArgs eventArgs) => _onApplyRequested(sender, eventArgs);

	private void ForwardEdited(object? sender, EventArgs eventArgs) => _onEdited?.Invoke(sender, eventArgs);
}
