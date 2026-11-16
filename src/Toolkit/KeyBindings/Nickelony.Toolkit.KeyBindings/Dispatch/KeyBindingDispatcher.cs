namespace Nickelony.Toolkit.KeyBindings;

/// <summary>Routes key presses to the command bound to the chord they form, buffering a chord in progress.</summary>
/// <remarks>
/// The dispatcher owns the pending-chord buffer but not the clock: the host decides when a buffered chord is abandoned
/// and calls <see cref="CancelPendingChord"/>. A chord belongs to the context it was started in, so a context change
/// between two strokes abandons the buffer. Not thread-safe: the host feeds it from its input thread.
/// </remarks>
public sealed class KeyBindingDispatcher : IKeyBindingDispatcher
{
	private readonly IKeyBindingResolver _keyBindings;
	private readonly Func<string, bool> _canRunCommand;
	private readonly Action<string> _runCommand;

	/// <param name="keyBindings">The lookup that resolves chords to commands, typically the binding service.</param>
	/// <param name="hooks">The command callbacks the dispatcher invokes.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="keyBindings"/> or a callback of <paramref name="hooks"/> is <see langword="null"/>.
	/// </exception>
	public KeyBindingDispatcher(IKeyBindingResolver keyBindings, KeyBindingDispatcherHooks hooks)
	{
		ArgumentNullException.ThrowIfNull(keyBindings);
		ArgumentNullException.ThrowIfNull(hooks.CanRunCommand);
		ArgumentNullException.ThrowIfNull(hooks.RunCommand);

		_keyBindings = keyBindings;
		_canRunCommand = hooks.CanRunCommand;
		_runCommand = hooks.RunCommand;
	}

	/// <summary>Whether a chord is buffered and waiting for its next stroke.</summary>
	public bool HasPendingChord => PendingChord.IsInitialized;

	/// <summary>The chord buffered so far, or the <see langword="default"/> chord when no chord is pending.</summary>
	public KeyChord PendingChord { get; private set; }

	/// <summary>
	/// The chord that the latest <see cref="KeyStrokeDispatchOutcome.Abandoned"/> outcome dropped, with the stroke
	/// that could not continue it last, or the <see langword="default"/> chord before the first abandonment.
	/// </summary>
	/// <remarks>
	/// A host shows it as the status of a combination that is no command, such as "(Ctrl+K, B) is not a command".
	/// It stays readable until the next abandonment.
	/// </remarks>
	public KeyChord AbandonedChord { get; private set; }

	/// <summary>
	/// The context token the buffered chord was started under, or <see langword="null"/> when no chord is buffered.
	/// </summary>
	/// <remarks>
	/// A priority chain compares it with the active token to route a continuation to its owner or abandon a chord
	/// started under a context that has since become inactive.
	/// </remarks>
	public string? PendingContext { get; private set; }

	/// <inheritdoc/>
	/// <remarks>
	/// A host that times chords out calls it when its own idle timeout elapses.
	/// </remarks>
	public void CancelPendingChord()
	{
		PendingContext = null;
		PendingChord = default;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// <para>
	/// The caller marks the input event consumed for <see cref="KeyStrokeDispatchOutcome.Dispatched"/>,
	/// <see cref="KeyStrokeDispatchOutcome.Pending"/> and <see cref="KeyStrokeDispatchOutcome.Abandoned"/>,
	/// because a buffered chord consumed the press.
	/// </para>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// A press starts or continues a chord only while a bound command
	/// that can run is still reachable from the buffered chord. When none is, the press drops the buffer and reports
	/// <see cref="KeyStrokeDispatchOutcome.NotHandled"/> if no chord was buffered, so a chord that cannot run
	/// never consumes its first press.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// If a chord was buffered, the press reports <see cref="KeyStrokeDispatchOutcome.Abandoned"/> and leaves
	/// the dropped combination in <see cref="AbandonedChord"/>, so the wrong second stroke of a chord is neither typed
	/// nor run as the control's own binding.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The same holds for a press that completes a bound chord whose command cannot run,
	/// unless the chord is also a strict prefix of a longer bound chord that a command that can run completes.
	/// Then the continuation wins, and the press is buffered.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A buffered chord is dropped when <paramref name="context"/> differs
	/// from the one it was started in, and then the press starts a fresh chord.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A chord that holds <see cref="KeyChord.MaxStrokeCount"/> strokes is dropped by the next press,
	/// which reports <see cref="KeyStrokeDispatchOutcome.Abandoned"/>.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A gesture (<see cref="KeyStroke.IsGesture"/>) is a chord of one stroke, so it ends a chord in progress
	/// and resolves alone.
	/// </description>
	/// </item>
	/// </list>
	/// <para>
	/// A press reads as a stroke by character and, when the key has a place on the keyboard, as a stroke by position.
	/// The dispatcher settles one reading per press. It probes the claims of the active context
	/// first and then the always-active claims, and within a tier it probes the reading by character before the reading
	/// by position.
	/// </para>
	/// <para>
	/// A probe settles the press when it completes a bound chord whose command can run,
	/// which is dispatched, or when it is a strict prefix of a bound chord that such a command completes,
	/// which becomes the pending chord. Hence a binding of the active context beats an always-active binding
	/// of the other kind of stroke, and when both readings of a press are bound to different commands in one tier,
	/// the binding by character runs. That keeps the binding by position reachable on a layout where the keys differ.
	/// <see cref="PendingChord"/> holds the readings that settled.
	/// </para>
	/// </remarks>
	public KeyStrokeDispatchOutcome Dispatch(KeyPress keyPress, string? context)
	{
		if (!keyPress.IsInitialized)
			return KeyStrokeDispatchOutcome.NotHandled;

		KeyStroke? characterStroke = keyPress.CharacterStroke;
		KeyStroke? positionStroke = keyPress.PositionStroke;

		// A chord belongs to the context it was started in. A context change abandons the buffered
		// strokes instead of letting them complete under a context they were never started in, and the press then starts a fresh
		// chord. A gesture is a chord of one stroke, so it never continues a sequence and ends the one in progress.
		if (HasPendingChord && (characterStroke is { IsGesture: true } || !string.Equals(PendingContext, context, StringComparison.Ordinal)))
			CancelPendingChord();

		// A chord of the largest stroke count cannot grow, whatever the resolver reports for it, so it is no prefix of a longer chord and the
		// stroke would only build a chord that KeyChord refuses.
		if (PendingChord.StrokeCount >= KeyChord.MaxStrokeCount)
			return Abandon(keyPress);

		// A press with no context has no claims of a context to probe, so it probes the always-active tier alone.
		if (
			context is not null
			&& TrySettle(characterStroke, positionStroke, context, tier: KeyBindingTier.Context, out KeyStrokeDispatchOutcome outcome)
		)
		{
			return outcome;
		}

		if (TrySettle(characterStroke, positionStroke, context, tier: KeyBindingTier.AlwaysActive, out outcome))
			return outcome;

		return Abandon(keyPress);
	}

	// A press that settles nothing drops the chord in progress. The press then belongs to that chord and is not offered to the
	// control, because a stroke that follows a chord prefix is part of the combination the user typed, whether or not it is bound.
	private KeyStrokeDispatchOutcome Abandon(KeyPress keyPress)
	{
		if (!HasPendingChord)
		{
			CancelPendingChord();
			return KeyStrokeDispatchOutcome.NotHandled;
		}

		AbandonedChord = PendingChord;

		// The wrong stroke closes the dropped chord unless the buffer is already as long as a chord may be.
		if (PendingChord.StrokeCount < KeyChord.MaxStrokeCount && (keyPress.CharacterStroke ?? keyPress.PositionStroke) is { } wrongStroke)
		{
			Span<KeyStroke> strokes = stackalloc KeyStroke[PendingChord.StrokeCount + 1];

			PendingChord.Strokes.CopyTo(strokes);
			strokes[^1] = wrongStroke;

			AbandonedChord = new KeyChord(strokes);
		}

		CancelPendingChord();
		return KeyStrokeDispatchOutcome.Abandoned;
	}

	// Probes the readings of a press against one tier, the reading by character first, and reports whether one of them settled the press.
	private bool TrySettle(
		KeyStroke? characterStroke,
		KeyStroke? positionStroke,
		string? context,
		KeyBindingTier tier,
		out KeyStrokeDispatchOutcome outcome
	)
	{
		outcome = KeyStrokeDispatchOutcome.NotHandled;

		return (characterStroke is { } character && TryProbe(reading: character, context, tier, out outcome))
			|| (positionStroke is { } position && TryProbe(reading: position, context, tier, out outcome));
	}

	private bool TryProbe(KeyStroke reading, string? context, KeyBindingTier tier, out KeyStrokeDispatchOutcome outcome)
	{
		// Build the candidate from a stack buffer so no throwaway array is materialized, and keep it as
		// the pending chord only once the reading is known to continue a chord.
		int bufferedCount = PendingChord.StrokeCount;
		Span<KeyStroke> candidateStrokes = stackalloc KeyStroke[bufferedCount + 1];

		PendingChord.Strokes.CopyTo(candidateStrokes);
		candidateStrokes[bufferedCount] = reading;

		var candidate = new KeyChord(candidateStrokes);

		if (_keyBindings.TryGetCommandId(keyChord: candidate, context, tier, out string? commandId) && _canRunCommand(commandId))
		{
			CancelPendingChord();
			_runCommand(commandId);

			outcome = KeyStrokeDispatchOutcome.Dispatched;
			return true;
		}

		// A reading from which no command that can run is reachable is not part of a chord in progress, so it is
		// left to the next probe, and then to the next dispatcher, exactly like a complete chord whose command cannot run.
		if (_keyBindings.IsChordPrefix(keyChord: candidate, context, tier, commandPredicate: _canRunCommand))
		{
			PendingContext = context;
			PendingChord = candidate;

			outcome = KeyStrokeDispatchOutcome.Pending;
			return true;
		}

		outcome = KeyStrokeDispatchOutcome.NotHandled;
		return false;
	}
}
