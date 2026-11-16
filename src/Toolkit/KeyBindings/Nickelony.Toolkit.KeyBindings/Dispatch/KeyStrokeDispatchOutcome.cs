namespace Nickelony.Toolkit.KeyBindings;

/// <summary>
/// Classifies what <see cref="KeyBindingDispatcher.Dispatch(KeyPress, string?)"/> did with a key press.
/// </summary>
/// <remarks>
/// The set is closed because a dispatcher gives one of four answers: the stroke left no trace, it joined a chord,
/// it completed one, or it broke one in progress. A priority chain needs no more to decide whether to offer the stroke
/// to the next dispatcher, so a <see langword="switch"/> over the outcome needs no default branch.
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

	/// <summary>The stroke could not continue the chord in progress, which the dispatcher dropped.</summary>
	/// <remarks>
	/// The stroke is consumed: it belongs to the combination the user began, so typing it or running
	/// the control's own binding for it would act on half of a chord. A host shows the dropped combination
	/// from the dispatcher's <see cref="KeyBindingDispatcher.AbandonedChord"/>. Only a stroke that follows a buffered
	/// chord reports it; a stroke that starts a chord, or follows a chord that a context change or a gesture ended,
	/// reports <see cref="NotHandled"/> when it binds nothing.
	/// </remarks>
	Abandoned = 3,
}
