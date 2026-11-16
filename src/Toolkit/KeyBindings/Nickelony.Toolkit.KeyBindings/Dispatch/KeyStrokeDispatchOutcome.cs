namespace Nickelony.Toolkit.KeyBindings;

/// <summary>
/// Classifies what <see cref="KeyBindingDispatcher.Dispatch(KeyPress, string?)"/> did with a key press.
/// </summary>
/// <remarks>
/// The set is closed because a dispatcher gives one of three answers: the stroke left no trace, it joined a chord,
/// or it completed one. A priority chain needs no more to decide whether to offer the stroke to the next dispatcher,
/// so a <see langword="switch"/> over the outcome needs no default branch.
/// </remarks>
public enum KeyStrokeDispatchOutcome
{
	/// <summary>No command was started, and the stroke neither started nor continued a chord.</summary>
	/// <remarks>
	/// A priority chain may offer the stroke to another dispatcher.
	/// </remarks>
	NotHandled = 0,

	/// <summary>The stroke started or continued a chord, which the dispatcher now owns.</summary>
	/// <remarks>
	/// The stroke is consumed: a priority chain must not offer it to another dispatcher.
	/// </remarks>
	Pending = 1,

	/// <summary>The stroke completed a bound chord and the dispatcher handed the command to the run callback.</summary>
	/// <remarks>
	/// The stroke is consumed. The outcome says that the command was handed on, not how its run ended:
	/// a run that is unavailable or fails reports it to the host that owns the callback. A key-event adapter
	/// also reports this outcome for the repeat of a consumed press, which hands nothing to the callback.
	/// </remarks>
	Dispatched = 2,
}
