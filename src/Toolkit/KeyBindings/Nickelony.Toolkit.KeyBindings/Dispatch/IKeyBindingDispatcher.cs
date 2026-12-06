namespace Nickelony.Toolkit.KeyBindings;

/// <summary>
/// Routes key presses to commands, so a toolkit adapter can feed one dispatcher or a chain
/// of them through the same call.
/// </summary>
/// <remarks>
/// <see cref="KeyBindingDispatcher"/> routes within one catalog and <see cref="KeyBindingDispatcherChain"/>
/// walks several of them in priority order. The interface carries no command id, because dispatching a stroke
/// never exposes it.
/// Members added after 1.0 arrive as default interface members, so a dispatcher that the host wrote keeps compiling.
/// </remarks>
public interface IKeyBindingDispatcher
{
	/// <summary>Tries to dispatch a key press to the command bound to the chord it forms.</summary>
	/// <param name="keyPress">
	/// The press to dispatch. It reads as a stroke by character and, when the key has a place, as a stroke by position.
	/// An uninitialized press is never bound, and a <see cref="KeyStroke"/> converts to the press that reads as it.
	/// </param>
	/// <param name="context">
	/// The active context token, or <see langword="null"/> for the always-active context. A host with no contexts
	/// passes <see langword="null"/>.
	/// </param>
	/// <returns>
	/// <see cref="KeyStrokeDispatchOutcome.Dispatched"/> when the press completed a bound chord
	/// and its command was handed to the run callback; <see cref="KeyStrokeDispatchOutcome.Pending"/> when it started
	/// or continued a chord; <see cref="KeyStrokeDispatchOutcome.Abandoned"/> when it could not continue
	/// the chord in progress; otherwise, <see cref="KeyStrokeDispatchOutcome.NotHandled"/>.
	/// </returns>
	/// <remarks>
	/// The caller marks the input event consumed for every outcome
	/// but <see cref="KeyStrokeDispatchOutcome.NotHandled"/>.
	/// </remarks>
	KeyStrokeDispatchOutcome Dispatch(KeyPress keyPress, string? context);

	/// <summary>Discards the chord in progress, if any, so the next stroke starts a fresh chord.</summary>
	/// <remarks>
	/// A host calls it when it decides a chord is abandoned, for example on Escape or when the focus leaves the control
	/// that raised the strokes. Calling it with no chord in progress does nothing.
	/// </remarks>
	void CancelPendingChord();
}
