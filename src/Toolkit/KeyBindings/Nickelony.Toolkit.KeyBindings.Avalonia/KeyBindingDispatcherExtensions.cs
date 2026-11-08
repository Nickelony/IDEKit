using Avalonia.Input;

namespace Nickelony.Toolkit.KeyBindings.Avalonia;

/// <summary>
/// Adapts Avalonia key events to the toolkit-neutral <see cref="IKeyBindingDispatcher"/>, which a single dispatcher and a dispatcher chain
/// both implement.
/// </summary>
public static class KeyBindingDispatcherExtensions
{
	/// <summary>Tries to dispatch an Avalonia key-down event to the command bound to the pressed key chord.</summary>
	/// <param name="dispatcher">The dispatcher or chain that resolves the bound command and starts it.</param>
	/// <param name="e">The Avalonia key-down event to inspect.</param>
	/// <param name="context">
	/// The active context token, or <see langword="null"/> for the always-active context. Pass the host's current token, for example the view mode
	/// of the control that raises the event; a host with no contexts passes <see langword="null"/>.
	/// </param>
	/// <param name="repeatGate">
	/// The gate that tells a new press from the repeat of a key still held, or <see langword="null"/> to dispatch every key-down event.
	/// </param>
	/// <param name="options">The filter options, or <see langword="null"/> for <see cref="KeyDownHandlingOptions.Default"/>.</param>
	/// <returns>
	/// <see cref="KeyStrokeDispatchOutcome.Dispatched"/> when a key chord was recognized, the command can run,
	/// and the command was handed to the run callback. <see cref="KeyStrokeDispatchOutcome.Pending"/> when the key continued or started a chord.
	/// A repeat the gate ignores reports the outcome of the consumed press it repeats. Otherwise, <see cref="KeyStrokeDispatchOutcome.NotHandled"/>,
	/// for events that are already handled, other repeats the gate ignores,
	/// AltGr events the options ignore, modifier-only strokes, IME-processed keys, and strokes that neither complete nor continue a bound chord.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="dispatcher"/> or <paramref name="e"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The method filters before it converts: an event that another handler already marked handled is never dispatched, because the caller
	/// owns the input route and respecting its decision is the only safe policy, and <paramref name="options"/> decides which further events are
	/// skipped (AltGr by default). The conversion notes of <see cref="KeyEventArgsExtensions.ToKeyStroke"/> apply to what remains.
	/// </para>
	/// <para>
	/// A repeat the gate ignores never runs the command again. When its stroke equals the stroke of the consumed press that the gate admitted,
	/// <see cref="KeyDownHandlingOptions.ConsumeRepeatOfConsumedPress"/> makes the call report that press's outcome, so a host that marks the event
	/// handled for every outcome but <see cref="KeyStrokeDispatchOutcome.NotHandled"/> keeps the repeat from a focused control that binds the same
	/// gesture. A press that no chord consumed leaves its repeats not handled, so a held unbound key still types.
	/// </para>
	/// <para>
	/// Avalonia's <see cref="KeyEventArgs"/> exposes no auto-repeat flag, so the adapter ignores repeats only through <paramref name="repeatGate"/>.
	/// Without a gate, a held key completes a chord that repeats its stroke, such as <c>Ctrl+K Ctrl+K</c>, and runs its command on every
	/// second event. The AltGr filter acts on Windows only; <see cref="KeyEventArgsExtensions.IsAltGr"/> says why and what it does elsewhere.
	/// <include file="../../../../shared/docs/KeyBindingDispatcherExtensions.xml" path="doc/members/member[@name='KeyBindingDispatcherExtensions.HandleKeyDown.Remarks.Handled']/*"/>
	/// </para>
	/// </remarks>
	public static KeyStrokeDispatchOutcome HandleKeyDown(
		this IKeyBindingDispatcher dispatcher,
		KeyEventArgs e,
		string? context,
		KeyRepeatGate? repeatGate = null,
		KeyDownHandlingOptions? options = null
	)
	{
		ArgumentNullException.ThrowIfNull(dispatcher);
		ArgumentNullException.ThrowIfNull(e);

		if (e.Handled)
			return KeyStrokeDispatchOutcome.NotHandled;

		KeyDownHandlingOptions effectiveOptions = options ?? KeyDownHandlingOptions.Default;

		if (repeatGate is not null && !repeatGate.Admit(e))
		{
			return effectiveOptions.ConsumeRepeatOfConsumedPress
				? repeatGate.GetOutcomeOfRepeatedPress(e.Key, e.ToKeyStroke())
				: KeyStrokeDispatchOutcome.NotHandled;
		}

		if (effectiveOptions.IgnoreAltGr && e.IsAltGr())
			return KeyStrokeDispatchOutcome.NotHandled;

		var keyStroke = e.ToKeyStroke();

		if (keyStroke is null)
			return KeyStrokeDispatchOutcome.NotHandled;

		KeyStrokeDispatchOutcome outcome = dispatcher.Dispatch(keyStroke.Value, context);

		if (outcome != KeyStrokeDispatchOutcome.NotHandled)
			repeatGate?.RecordConsumedPress(e.Key, keyStroke.Value, outcome);

		return outcome;
	}

	/// <summary>Cancels the pending chord of the dispatcher when the focus leaves <paramref name="scope"/> or its window is deactivated.</summary>
	/// <param name="dispatcher">The dispatcher or chain whose pending chord is discarded.</param>
	/// <param name="scope">The element whose focus loss and window deactivation end a chord, such as the window that routes every key press.</param>
	/// <returns>A subscription that stops the cancellation when disposed.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="dispatcher"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <include file="../../../../shared/docs/KeyBindingDispatcherExtensions.xml" path="doc/members/member[@name='KeyBindingDispatcherExtensions.CancelPendingChordOnFocusLoss.Remarks']/*"/>
	/// </remarks>
	public static IDisposable CancelPendingChordOnFocusLoss(this IKeyBindingDispatcher dispatcher, InputElement scope)
	{
		ArgumentNullException.ThrowIfNull(dispatcher);
		ArgumentNullException.ThrowIfNull(scope);

		return new ScopeFocusSubscription(scope, dispatcher.CancelPendingChord);
	}
}
