using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;

namespace Nickelony.Toolkit.KeyBindings.Wpf;

/// <summary>
/// Adapts WPF key events to the UI-framework-neutral <see cref="IKeyBindingDispatcher"/>, which a single dispatcher
/// and a dispatcher chain both implement.
/// </summary>
public static class KeyBindingDispatcherExtensions
{
	// The last consumed press per dispatcher, so the ignored repeat of a held key can report the outcome of the press it repeats.
	private static readonly ConditionalWeakTable<
		IKeyBindingDispatcher,
		StrongBox<(KeyPress Press, KeyStrokeDispatchOutcome Outcome)>
	> s_consumedPresses = [];

	/// <summary>Tries to dispatch a WPF key-down event to the command bound to the pressed key chord.</summary>
	/// <param name="dispatcher">The dispatcher or chain that resolves the bound command and starts it.</param>
	/// <param name="e">The WPF key-down event to inspect.</param>
	/// <param name="context">
	/// The active context token, or <see langword="null"/> for the always-active context.
	/// Pass the host's current token, for example the view mode of the control that raises the event;
	/// a host with no contexts passes <see langword="null"/>.
	/// </param>
	/// <param name="options">
	/// The filter options, or <see langword="null"/> for <see cref="KeyDownHandlingOptions.Default"/>.
	/// </param>
	/// <returns>
	/// <para>
	/// The outcome of the press:
	/// </para>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// <see cref="KeyStrokeDispatchOutcome.Dispatched"/> when a key chord was recognized, the command can run,
	/// and the command was handed to the run callback.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// <see cref="KeyStrokeDispatchOutcome.Pending"/> when the key continued or started a chord.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// <see cref="KeyStrokeDispatchOutcome.Abandoned"/> when the key could not continue the chord in progress.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// Otherwise, <see cref="KeyStrokeDispatchOutcome.NotHandled"/> for events
	/// that are already handled, other auto-repeat and AltGr events the options ignore, modifier-only strokes,
	/// IME-processed keys with no modifier other than Shift, and strokes that neither complete nor continue a bound
	/// chord when no chord is in progress.
	/// </description>
	/// </item>
	/// </list>
	/// <para>
	/// An auto-repeat the options ignore reports the outcome of the consumed press it repeats.
	/// </para>
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="dispatcher"/> or <paramref name="e"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The method filters before it converts: an event that another handler already marked
	/// handled is never dispatched, and <paramref name="options"/> decides which further events are skipped (auto-repeat and AltGr by default).
	/// The conversion notes of <see cref="KeyEventArgsExtensions.ToKeyPress"/> apply to what remains. A press that an input method processed
	/// dispatches only while a modifier other than Shift is held, because an unmodified key during a composition belongs to the input method.
	/// A dead key dispatches by its place alone, unless <see cref="KeyDownHandlingOptions.MatchDeadKeyByCharacter"/> lets it match a binding
	/// by character too.
	/// </para>
	/// <para>
	/// A skipped auto-repeat never runs the command again, and <see cref="KeyDownHandlingOptions.ConsumeRepeatOfConsumedPress"/> decides
	/// what the call reports for it.
	/// </para>
	/// <para>
	/// <include file="../../../../shared/docs/KeyBindingDispatcherExtensions.xml" path="doc/members/member[@name='KeyBindingDispatcherExtensions.HandleKeyDown.Remarks.Handled']/*"/>
	/// </para>
	/// </remarks>
	public static KeyStrokeDispatchOutcome HandleKeyDown(
		this IKeyBindingDispatcher dispatcher,
		KeyEventArgs e,
		string? context,
		KeyDownHandlingOptions? options = null
	)
	{
		ArgumentNullException.ThrowIfNull(dispatcher);
		ArgumentNullException.ThrowIfNull(e);

		return HandleKeyDownCore(dispatcher, e, context, options, readPress: static keyEvent => keyEvent.ToKeyPress());
	}

	// The press of the event comes from a delegate, so a test names the place of a key without the layout of the machine.
	internal static KeyStrokeDispatchOutcome HandleKeyDownCore(
		IKeyBindingDispatcher dispatcher,
		KeyEventArgs e,
		string? context,
		KeyDownHandlingOptions? options,
		Func<KeyEventArgs, KeyPress?> readPress
	)
	{
		if (e.Handled)
			return KeyStrokeDispatchOutcome.NotHandled;

		KeyDownHandlingOptions effectiveOptions = options ?? KeyDownHandlingOptions.Default;

		if (effectiveOptions.IgnoreAutoRepeat && e.IsRepeat)
		{
			return effectiveOptions.ConsumeRepeatOfConsumedPress
				? GetOutcomeOfRepeatedPress(dispatcher, ReadPress(e, effectiveOptions, readPress))
				: KeyStrokeDispatchOutcome.NotHandled;
		}

		KeyStrokeDispatchOutcome outcome = KeyStrokeDispatchOutcome.NotHandled;
		KeyPress? keyPress = effectiveOptions.IgnoreAltGr && e.IsAltGr() ? null : ReadDispatchablePress(e, effectiveOptions, readPress);

		if (keyPress is not null)
			outcome = dispatcher.Dispatch(keyPress.Value, context);

		RememberPress(dispatcher, outcome == KeyStrokeDispatchOutcome.NotHandled ? null : keyPress, outcome);

		return outcome;
	}

	/// <summary>Tries to dispatch a WPF mouse button press to the command bound to the gesture it makes.</summary>
	/// <param name="dispatcher">The dispatcher or chain that resolves the bound command and starts it.</param>
	/// <param name="e">The WPF mouse button-down event to inspect.</param>
	/// <param name="context">
	/// The active context token, or <see langword="null"/> for the always-active context. A host with no contexts
	/// passes <see langword="null"/>.
	/// </param>
	/// <returns>
	/// <see cref="KeyStrokeDispatchOutcome.Dispatched"/> when a gesture was recognized,
	/// the command can run, and the command
	/// was handed to the run callback; otherwise, <see cref="KeyStrokeDispatchOutcome.NotHandled"/> for an event
	/// that is already handled, a press that is no mouse press, or a gesture that no runnable command is bound to.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="dispatcher"/> or <paramref name="e"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// A gesture is a chord of one stroke, so a press ends a chord in progress. A caller that dispatches
	/// in the tunneling phase marks the event handled for <see cref="KeyStrokeDispatchOutcome.Dispatched"/>,
	/// which keeps the control under the pointer from acting on the same press, and one that needs the control to act
	/// first dispatches as the press bubbles. The caller feeds <see cref="ModifierDoubleTapDetector.HandleOtherInput"/>
	/// for every press, so a click between two taps of a modifier breaks the double tap. The conversion notes
	/// of <see cref="MouseButtonEventArgsExtensions.ToKeyStroke(MouseButtonEventArgs)"/> apply.
	/// </remarks>
	public static KeyStrokeDispatchOutcome HandleMouseDown(this IKeyBindingDispatcher dispatcher, MouseButtonEventArgs e, string? context)
	{
		ArgumentNullException.ThrowIfNull(dispatcher);
		ArgumentNullException.ThrowIfNull(e);

		if (e.Handled)
			return KeyStrokeDispatchOutcome.NotHandled;

		return e.ToKeyStroke() is { } keyStroke ? dispatcher.Dispatch(keyStroke, context) : KeyStrokeDispatchOutcome.NotHandled;
	}

	/// <summary>
	/// Cancels the pending chord of the dispatcher and forgets its consumed press when the focus leaves
	/// <paramref name="scope"/> or its window is deactivated.
	/// </summary>
	/// <param name="dispatcher">The dispatcher or chain whose pending chord and consumed press are discarded.</param>
	/// <param name="scope">
	/// The element whose focus loss and window deactivation end a chord, such as the window that routes
	/// every key press.
	/// </param>
	/// <returns>A subscription that stops the cancellation when disposed.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="dispatcher"/> or <paramref name="scope"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// <para>
	/// <include file="../../../../shared/docs/KeyBindingDispatcherExtensions.xml" path="doc/members/member[@name='KeyBindingDispatcherExtensions.CancelPendingChordOnFocusLoss.Remarks']/*"/>
	/// </para>
	/// <para>
	/// <see cref="HandleKeyDown"/> remembers the last press that it consumed so that it can report the repeat of that press as consumed.
	/// The adapter observes key-down events alone, and a key released while another window has the focus raises its key-up there, so a key held
	/// across a window switch would otherwise deliver a repeat that reports the outcome of the stale press. The same focus loss forgets that press,
	/// and the repeat reaches the focused control.
	/// </para>
	/// </remarks>
	public static IDisposable CancelPendingChordOnFocusLoss(this IKeyBindingDispatcher dispatcher, FrameworkElement scope)
	{
		ArgumentNullException.ThrowIfNull(dispatcher);
		ArgumentNullException.ThrowIfNull(scope);

		return new ScopeFocusSubscription(
			scope,

			() =>
			{
				dispatcher.CancelPendingChord();
				s_consumedPresses.Remove(dispatcher);
			}
		);
	}

	// An unmodified key during a composition belongs to the input method, so a press it processed dispatches only with a modifier other than Shift held.
	private static KeyPress? ReadDispatchablePress(KeyEventArgs e, KeyDownHandlingOptions options, Func<KeyEventArgs, KeyPress?> readPress)
	{
		KeyPress? keyPress = ReadPress(e, options, readPress);
		return e.Key == Key.ImeProcessed && keyPress is { } value && (value.Modifiers & ~KeyModifiers.Shift) == KeyModifiers.None ? null : keyPress;
	}

	// A dead key has no key of the model, so a host that binds a character on one asks for the key that the dead key processed.
	// The remembered press and its repeat are read the same way, so the repeat of a consumed dead key compares equal.
	private static KeyPress? ReadPress(KeyEventArgs e, KeyDownHandlingOptions options, Func<KeyEventArgs, KeyPress?> readPress)
	{
		KeyPress? keyPress = readPress(e);

		if (!options.MatchDeadKeyByCharacter || e.Key != Key.DeadCharProcessed)
			return keyPress;

		KeyCode? character = KeyCodeConversion.ToKeyCode(e.DeadCharProcessedKey);

		if (character is null)
			return keyPress;

		return new KeyPress(
			key: character,
			position: keyPress?.Position,
			modifiers: keyPress?.Modifiers ?? KeyEventArgsExtensions.ReadModifiers(e.KeyboardDevice)
		);
	}

	private static KeyStrokeDispatchOutcome GetOutcomeOfRepeatedPress(IKeyBindingDispatcher dispatcher, KeyPress? repeatedPress)
	{
		if (!s_consumedPresses.TryGetValue(dispatcher, out StrongBox<(KeyPress Press, KeyStrokeDispatchOutcome Outcome)>? press))
			return KeyStrokeDispatchOutcome.NotHandled;

		return press.Value.Press == repeatedPress ? press.Value.Outcome : KeyStrokeDispatchOutcome.NotHandled;
	}

	private static void RememberPress(IKeyBindingDispatcher dispatcher, KeyPress? consumedPress, KeyStrokeDispatchOutcome outcome)
	{
		if (consumedPress is null)
		{
			// A press that nobody consumed ends the claim of the earlier press, so the repeats of this key reach the focused control.
			s_consumedPresses.Remove(dispatcher);
			return;
		}

		s_consumedPresses.AddOrUpdate(dispatcher, new((consumedPress.Value, outcome)));
	}
}
