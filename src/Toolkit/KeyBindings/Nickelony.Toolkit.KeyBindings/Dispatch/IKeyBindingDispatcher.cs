namespace Nickelony.Toolkit.KeyBindings;

/// <summary>Routes strokes to commands, so a toolkit adapter can feed one dispatcher or a chain of them through the same call.</summary>
/// <remarks>
/// <see cref="KeyBindingDispatcher"/> routes within one catalog and <see cref="KeyBindingDispatcherChain"/> walks several of them in priority order.
/// The interface carries no command id, because dispatching a stroke never exposes it.
/// </remarks>
public interface IKeyBindingDispatcher
{
	/// <summary>Tries to dispatch a stroke to the command bound to the chord it forms.</summary>
	/// <param name="keyStroke">The stroke to dispatch. An uninitialized stroke is never bound.</param>
	/// <param name="context">
	/// The active context token, or <see langword="null"/> for the always-active context. A host with no contexts passes <see langword="null"/>.
	/// </param>
	/// <returns>
	/// <see cref="KeyStrokeDispatchOutcome.Dispatched"/> when the stroke completed a bound chord
	/// and its command was handed to the run callback, <see cref="KeyStrokeDispatchOutcome.Pending"/> when the stroke started or continued a chord,
	/// or <see cref="KeyStrokeDispatchOutcome.NotHandled"/> when it did neither. The caller marks the input event consumed for the first two.
	/// </returns>
	KeyStrokeDispatchOutcome Dispatch(KeyStroke keyStroke, string? context);

	/// <summary>Discards the chord in progress, if any, so the next stroke starts a fresh chord.</summary>
	/// <remarks>
	/// A host calls it when it decides a chord is abandoned, for example on Escape or when the focus leaves the control that raised the strokes.
	/// Calling it with no chord in progress does nothing.
	/// </remarks>
	void CancelPendingChord();
}
