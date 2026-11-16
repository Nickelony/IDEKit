namespace Nickelony.Toolkit.KeyBindings;

/// <summary>Dispatches strokes across a priority-ordered chain of context dispatchers.</summary>
/// <remarks>
/// A host that routes input by context composes one service and dispatcher per context, ordered from the most specific
/// to the least specific, and evaluates them as one chain. The chain copies and validates
/// its dispatchers once, when it is constructed.
/// </remarks>
public sealed class KeyBindingDispatcherChain : IKeyBindingDispatcher
{
	private readonly KeyBindingDispatcher[] _dispatchers;

	/// <param name="dispatchers">The dispatchers to evaluate, from the highest to the lowest priority.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="dispatchers"/> or one of its elements is <see langword="null"/>.
	/// </exception>
	public KeyBindingDispatcherChain(IReadOnlyList<KeyBindingDispatcher> dispatchers)
	{
		ArgumentNullException.ThrowIfNull(dispatchers);

		_dispatchers = new KeyBindingDispatcher[dispatchers.Count];

		for (int index = 0; index < _dispatchers.Length; index++)
			_dispatchers[index] = dispatchers[index] ?? throw new ArgumentNullException($"{nameof(dispatchers)}[{index}]");
	}

	/// <summary>
	/// Whether a dispatcher of the chain holds a chord in progress, which a host abandons on Escape or focus loss.
	/// </summary>
	public bool HasPendingChord => Array.Exists(_dispatchers, dispatcher => dispatcher.HasPendingChord);

	/// <summary>
	/// The chord buffered by the dispatcher that holds one, or the <see langword="default"/> chord when no chord
	/// is pending.
	/// </summary>
	/// <remarks>
	/// A status bar shows it as the hint of a chord in progress. Once a dispatcher holds a chord, the chain routes
	/// every press to it, so at most one dispatcher of the chain buffers a chord; the highest priority wins when a host
	/// feeds the dispatchers directly.
	/// </remarks>
	public KeyChord PendingChord
	{
		get
		{
			foreach (KeyBindingDispatcher dispatcher in _dispatchers)
			{
				if (dispatcher.HasPendingChord)
					return dispatcher.PendingChord;
			}

			return default;
		}
	}

	/// <summary>
	/// The chord that the latest <see cref="KeyStrokeDispatchOutcome.Abandoned"/> outcome
	/// of the chain dropped, with the stroke that could not continue it last, or the <see langword="default"/> chord
	/// before the first abandonment.
	/// </summary>
	public KeyChord AbandonedChord { get; private set; }

	/// <inheritdoc/>
	/// <remarks>
	/// The chain discards the chord of every dispatcher it holds.
	/// </remarks>
	public void CancelPendingChord()
	{
		foreach (KeyBindingDispatcher dispatcher in _dispatchers)
			dispatcher.CancelPendingChord();
	}

	/// <summary>Dispatches a key press through the dispatchers in priority order.</summary>
	/// <param name="keyPress">The key press to dispatch. An uninitialized press is never bound.</param>
	/// <param name="context">
	/// The active context token, or <see langword="null"/> for the always-active context. Every dispatcher receives
	/// the same token, because the host has one active context.
	/// </param>
	/// <returns>
	/// The outcome reported by the dispatcher that handled the press,
	/// or <see cref="KeyStrokeDispatchOutcome.NotHandled"/> when no dispatcher did.
	/// </returns>
	/// <remarks>
	/// A press that continues a chord goes to the dispatcher that started it and that outcome is final,
	/// so a lower-priority context cannot steal the continuation, and a press that cannot continue it reports
	/// <see cref="KeyStrokeDispatchOutcome.Abandoned"/> instead of reaching another dispatcher; a buffered chord
	/// whose context has since become inactive is abandoned and the press is dispatched as fresh. With no pending chord
	/// the chain stops at the first dispatcher that dispatches the press or starts a chord; a command that is bound
	/// but cannot run does not swallow the press.
	/// </remarks>
	public KeyStrokeDispatchOutcome Dispatch(KeyPress keyPress, string? context)
	{
		foreach (KeyBindingDispatcher dispatcher in _dispatchers)
		{
			if (!dispatcher.HasPendingChord)
				continue;

			if (string.Equals(dispatcher.PendingContext, context, StringComparison.Ordinal))
			{
				KeyStrokeDispatchOutcome continuation = dispatcher.Dispatch(keyPress, context);

				if (continuation == KeyStrokeDispatchOutcome.Abandoned)
					AbandonedChord = dispatcher.AbandonedChord;

				return continuation;
			}

			// The chord was started in a context that has since become inactive, so its strokes cannot be
			// completed here. Abandoning the buffer lets the ordinary priority walk below dispatch the
			// stroke as a fresh stroke, which keeps the mode change from swallowing it.
			dispatcher.CancelPendingChord();
		}

		foreach (KeyBindingDispatcher dispatcher in _dispatchers)
		{
			KeyStrokeDispatchOutcome outcome = dispatcher.Dispatch(keyPress, context);

			if (outcome != KeyStrokeDispatchOutcome.NotHandled)
				return outcome;
		}

		return KeyStrokeDispatchOutcome.NotHandled;
	}
}
