using Avalonia.Input;
using Avalonia.Interactivity;

namespace Nickelony.Toolkit.KeyBindings.Avalonia;

/// <summary>
/// Admits the press of a key once while the key is held, because Avalonia reports no auto-repeat flag
/// on <see cref="KeyEventArgs"/>.
/// </summary>
/// <remarks>
/// <para>
/// The gate records each admitted key and forgets it when the key is released.
/// It observes <see cref="InputElement.KeyUpEvent"/> on the tunnel stage of every element of the application,
/// handled events included, so a release that another handler consumed, or that went to a popup or another window,
/// still clears the key. It forgets every key too when focus leaves the scope, also into a popup of the scope,
/// and when the window that contains the scope is deactivated, because a release that goes to another application
/// is not observed at all.
/// </para>
/// <para>
/// The gate is not thread-safe: it observes input events and must be created, used and disposed on the UI thread.
/// </para>
/// </remarks>
public sealed class KeyRepeatGate : IDisposable
{
	// Each held key maps to the consumed press that started it, or to the default value when the press was not consumed. A held key is the pair of its
	// physical key and its key, because the key alone cannot tell two places apart when a layout gives them one key.
	private readonly Dictionary<(PhysicalKey PhysicalKey, Key Key), (KeyPress Press, KeyStrokeDispatchOutcome Outcome)> _heldKeys = [];
	private readonly InputElement _scope;
	private readonly ScopeFocusSubscription _focus;
	private readonly IDisposable _releases;

	private bool _isDisposed;

	/// <summary>Creates a gate that observes the key releases and the focus loss of <paramref name="scope"/>.</summary>
	/// <param name="scope">
	/// The element whose key releases the gate observes, such as the window that routes every key press to the adapter.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
	public KeyRepeatGate(InputElement scope)
	{
		ArgumentNullException.ThrowIfNull(scope);

		_scope = scope;

		// A release that goes to a popup or to another window of the application never reaches the scope, and a scope with no focused element sees no
		// focus loss when a popup takes the focus. The gate therefore observes the release at every element of the application.
		_releases = InputElement.KeyUpEvent.AddClassHandler<InputElement>(
			handler: HandleKeyUp,
			routes: RoutingStrategies.Tunnel,
			handledEventsToo: true
		);

		_focus = new ScopeFocusSubscription(_scope, Reset, countsPopupsAsInside: false);
	}

	/// <summary>Records a key press and tells whether the key was up before it.</summary>
	/// <param name="e">The key-down event to inspect.</param>
	/// <returns>
	/// <see langword="true"/> when the key was not held, so the press is new; <see langword="false"/> when the key
	/// is still held from an earlier press, so the event is a repeat.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="e"/> is <see langword="null"/>.</exception>
	/// <exception cref="ObjectDisposedException">
	/// The gate is disposed, because it observes no releases then and would hold every key forever.
	/// </exception>
	public bool Admit(KeyEventArgs e)
	{
		ArgumentNullException.ThrowIfNull(e);
		ObjectDisposedException.ThrowIf(_isDisposed, this);

		return _heldKeys.TryAdd((e.PhysicalKey, e.Key), default);
	}

	internal void RecordConsumedPress(KeyEventArgs e, KeyPress press, KeyStrokeDispatchOutcome outcome)
	{
		// A command that ran during the dispatch can reset the gate, and the reset wins over the press that started it.
		if (_heldKeys.ContainsKey((e.PhysicalKey, e.Key)))
			_heldKeys[(e.PhysicalKey, e.Key)] = (press, outcome);
	}

	internal KeyStrokeDispatchOutcome GetOutcomeOfRepeatedPress(KeyEventArgs e, KeyPress? press)
	{
		if (press is null || !_heldKeys.TryGetValue((e.PhysicalKey, e.Key), out (KeyPress Press, KeyStrokeDispatchOutcome Outcome) held))
			return KeyStrokeDispatchOutcome.NotHandled;

		return held.Press == press ? held.Outcome : KeyStrokeDispatchOutcome.NotHandled;
	}

	/// <summary>Forgets every held key, so the next press of each key is admitted.</summary>
	public void Reset() => _heldKeys.Clear();

	/// <summary>Detaches every handler from the scope and its window, and forgets the held keys.</summary>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;

		_releases.Dispose();

		_focus.Dispose();
		Reset();
	}

	private void HandleKeyUp(InputElement sender, KeyEventArgs e) => _heldKeys.Remove((e.PhysicalKey, e.Key));
}
