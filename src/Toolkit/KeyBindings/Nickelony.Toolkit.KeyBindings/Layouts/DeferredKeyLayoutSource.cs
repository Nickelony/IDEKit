using Nickelony.Toolkit.AsyncCoordination.Callbacks;

namespace Nickelony.Toolkit.KeyBindings;

/// <summary>
/// Stands for the layout source of a window that does not exist yet, so a service can be created before the window
/// whose keyboard layout it follows.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Current"/> is <see cref="KeyLayout.UsQwerty"/> until a host calls <see cref="Attach"/>, and then it is
/// the layout of the attached source. <see cref="Changed"/> forwards the event of the attached source, and it is raised
/// when a source is attached and when it is detached, so a service that was built on the layout before builds its
/// shortcut text again.
/// </para>
/// <para>
/// One source is attached at a time. Attaching another source replaces the first, and the handle of the first then
/// detaches nothing more. Every member is safe to call from any thread, and <see cref="Changed"/> is raised outside any
/// lock of this type, on the thread of <see cref="Attach"/> or of the disposal of the handle, or on the thread on which
/// the attached source raised its own event.
/// </para>
/// <para>
/// A subscriber of <see cref="Changed"/> that throws is contained and its exception goes to the <c>reportFault</c> of
/// the constructor, so the other subscribers still run, <see cref="Attach"/> still returns its handle, the disposal of
/// the handle does not throw and a read of <see cref="Current"/> does not throw for a subscriber.
/// </para>
/// </remarks>
public sealed class DeferredKeyLayoutSource : IKeyLayoutSource
{
	private readonly object _syncRoot = new();
	private readonly Action<Exception> _reportFault;

	private volatile SourceSubscription? _subscription;

	/// <summary>Creates a source with no attached source, which reads <see cref="KeyLayout.UsQwerty"/>.</summary>
	/// <param name="reportFault">
	/// Receives the exception of a subscriber of <see cref="Changed"/> that threw, or <see langword="null"/> to drop it.
	/// </param>
	public DeferredKeyLayoutSource(Action<Exception>? reportFault = null) => _reportFault = reportFault ?? (static _ => { });

	/// <summary>The layout of the attached source, or <see cref="KeyLayout.UsQwerty"/> while none is attached.</summary>
	public KeyLayout Current => _subscription?.Source.Current ?? KeyLayout.UsQwerty;

	/// <summary>
	/// Raised after a source was attached or detached, and after the attached source raised its own event, so a reader
	/// asks <see cref="Current"/> again.
	/// </summary>
	public event EventHandler? Changed;

	/// <summary>
	/// Makes a source the one whose layout this type reports, until the returned handle is disposed or another source is
	/// attached.
	/// </summary>
	/// <param name="source">The source of the window, such as the layout source of a toolkit adapter.</param>
	/// <returns>
	/// A handle whose disposal detaches the source and leaves <see cref="Current"/> at
	/// <see cref="KeyLayout.UsQwerty"/>; the disposal leaves <see cref="Current"/> and <see cref="Changed"/> alone when
	/// another source replaced this one or the handle was disposed already, and it never disposes the source.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
	public IDisposable Attach(IKeyLayoutSource source)
	{
		ArgumentNullException.ThrowIfNull(source);

		var subscription = new SourceSubscription(this, source);
		SourceSubscription? replaced;

		lock (_syncRoot)
		{
			replaced = _subscription;
			_subscription = subscription;
		}

		replaced?.Unsubscribe();
		subscription.Subscribe();

		RaiseChanged();

		return subscription;
	}

	private void Detach(SourceSubscription subscription)
	{
		bool wasCurrent;

		lock (_syncRoot)
		{
			wasCurrent = ReferenceEquals(_subscription, subscription);

			if (wasCurrent)
				_subscription = null;
		}

		// A replaced subscription unsubscribes too, because a racing Attach may have subscribed it after the replacement removed it.
		subscription.Unsubscribe();

		if (wasCurrent)
			RaiseChanged();
	}

	private void RaiseChanged()
	{
		if (Changed is not { } subscribers)
			return;

		foreach (Delegate subscriber in subscribers.GetInvocationList())
		{
			var handler = (EventHandler)subscriber;
			CallbackContainment.TryRun(() => handler(this, EventArgs.Empty), _reportFault);
		}
	}

	/// <summary>Forwards the event of one attached source, until the source is replaced or detached.</summary>
	private sealed class SourceSubscription : IDisposable
	{
		private readonly DeferredKeyLayoutSource _owner;

		internal SourceSubscription(DeferredKeyLayoutSource owner, IKeyLayoutSource source)
		{
			_owner = owner;
			Source = source;
		}

		internal IKeyLayoutSource Source { get; }

		public void Dispose() => _owner.Detach(this);

		internal void Subscribe() => Source.Changed += HandleChanged;
		internal void Unsubscribe() => Source.Changed -= HandleChanged;

		// An event that was already on its way when the source was replaced or detached reports nothing.
		private void HandleChanged(object? sender, EventArgs e)
		{
			if (ReferenceEquals(_owner._subscription, this))
				_owner.RaiseChanged();
		}
	}
}
