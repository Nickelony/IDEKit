namespace Nickelony.Toolkit.KeyBindings;

/// <summary>
/// Forwards the layout change of a source to a key binding service without keeping the service alive.
/// </summary>
/// <remarks>
/// A source normally lives as long as the process, and the service is not disposable, because a mutation that waits
/// on its gate must not fault. The source holds the subscription, and the subscription holds the service weakly,
/// so a source that outlives a service does not keep it alive. A subscription whose service was collected removes
/// itself on the next change.
/// </remarks>
internal sealed class WeakLayoutSubscription
{
	private readonly WeakReference<KeyBindingService> _service;
	private readonly IKeyLayoutSource _source;

	private WeakLayoutSubscription(IKeyLayoutSource source, KeyBindingService service)
	{
		_source = source;
		_service = new WeakReference<KeyBindingService>(service);
	}

	/// <summary>Subscribes a service to the layout changes of a source.</summary>
	/// <param name="source">The source whose <see cref="IKeyLayoutSource.Changed"/> event is observed.</param>
	/// <param name="service">
	/// The service that builds its display text again when the layout changes; it is held weakly.
	/// </param>
	internal static void Attach(IKeyLayoutSource source, KeyBindingService service)
	{
		var subscription = new WeakLayoutSubscription(source, service);
		source.Changed += subscription.HandleChanged;
	}

	private void HandleChanged(object? sender, EventArgs e)
	{
		if (_service.TryGetTarget(out KeyBindingService? service))
			service.HandleLayoutChanged();
		else
			_source.Changed -= HandleChanged;
	}
}
