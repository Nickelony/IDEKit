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
/// detaches nothing. Every member is safe to call from any thread, and <see cref="Changed"/> is raised on the thread of
/// the call that caused it, outside any lock of this type.
/// </para>
/// </remarks>
public sealed class DeferredKeyLayoutSource : IKeyLayoutSource
{
	private readonly object _syncRoot = new();

	private volatile SourceSubscription? _subscription;

	/// <summary>The layout of the attached source, or <see cref="KeyLayout.UsQwerty"/> while none is attached.</summary>
	public KeyLayout Current => _subscription?.Source.Current ?? KeyLayout.UsQwerty;

	/// <summary>
	/// Raised after a source was attached or detached, and after the attached source raised its own event, so a reader
	/// asks <see cref="Current"/> again.
	/// </summary>
	public event EventHandler? Changed;

	/// <summary>Makes a source the one whose layout this type reports, until the returned handle is disposed.</summary>
	/// <param name="source">The source of the window, such as the layout source of a toolkit adapter.</param>
	/// <returns>
	/// A handle whose disposal detaches the source and leaves <see cref="Current"/> at
	/// <see cref="KeyLayout.UsQwerty"/>; the disposal does nothing when another source replaced this one or the handle
	/// was disposed already, and it never disposes the source.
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
		lock (_syncRoot)
		{
			if (!ReferenceEquals(_subscription, subscription))
				return;

			_subscription = null;
		}

		subscription.Unsubscribe();
		RaiseChanged();
	}

	private void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);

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
