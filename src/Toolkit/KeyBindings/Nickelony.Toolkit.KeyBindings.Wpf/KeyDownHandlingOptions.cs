using System.Windows.Input;

namespace Nickelony.Toolkit.KeyBindings.Wpf;

/// <summary>
/// Controls which WPF key-down events <see cref="KeyBindingDispatcherExtensions.HandleKeyDown"/> dispatches
/// to the bound command.
/// </summary>
/// <remarks>
/// The options only filter <em>which</em> events are considered; an event that another handler already marked handled
/// is never dispatched, whatever the options say.
/// </remarks>
public sealed record KeyDownHandlingOptions
{
	/// <summary>The options used when a caller supplies none: every option takes its default.</summary>
	public static KeyDownHandlingOptions Default { get; } = new();

	/// <summary>Whether events raised by an auto-repeating (held) key are ignored.</summary>
	/// <remarks>
	/// Defaults to <see langword="true"/>, so a held key runs its command once. Set to <see langword="false"/>
	/// for commands that are meant to repeat, such as a caret movement.
	/// </remarks>
	public bool IgnoreAutoRepeat { get; init; } = true;

	/// <summary>
	/// Whether the repeat of a key press that <see cref="KeyBindingDispatcherExtensions.HandleKeyDown"/> consumed
	/// is consumed too.
	/// </summary>
	/// <remarks>
	/// Defaults to <see langword="true"/>: an ignored repeat reports the outcome of the press it repeats,
	/// so a host that marks the event handled for every outcome but <see cref="KeyStrokeDispatchOutcome.NotHandled"/>
	/// keeps the repeat from a focused control that binds the same gesture. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/KeyBindingsHostingGuide.md#altgr-and-auto-repeat">guide</see>
	/// lists the cases.
	/// </remarks>
	public bool ConsumeRepeatOfConsumedPress { get; init; } = true;

	/// <summary>Whether AltGr strokes are ignored.</summary>
	/// <remarks>
	/// Defaults to <see langword="true"/>, because an AltGr stroke types a character and must not match
	/// a Ctrl+Alt binding. Set to <see langword="false"/> on a host that binds Ctrl+Alt deliberately.
	/// <see cref="KeyEventArgsExtensions.IsAltGr"/> describes the detection.
	/// </remarks>
	public bool IgnoreAltGr { get; init; } = true;

	/// <summary>Whether a dead key can match a binding by character as well as a binding by position.</summary>
	/// <remarks>
	/// <para>
	/// Defaults to <see langword="false"/>, so a dead key matches bindings by position alone
	/// and no host changes behavior without asking. WPF reports a dead key as <see cref="Key.DeadCharProcessed"/>,
	/// which has no key of the model, so a binding by character on a key that a layout
	/// makes dead never dispatches. Examples are the circumflex on a French AZERTY layout, the circumflex and the acute
	/// on a German layout, and the grave, the tilde and the quote on the US-International layout. Set the option
	/// to <see langword="true"/> on a host that binds such a key by character, and the press also carries the key
	/// of <see cref="KeyEventArgs.DeadCharProcessedKey"/>.
	/// </para>
	/// <para>
	/// A dead key that no binding names is still <see cref="KeyStrokeDispatchOutcome.NotHandled"/>, so the focused
	/// control composes its text as before. <see cref="KeyEventArgsExtensions.ToKeyPress"/> keeps its reading
	/// of a dead key by place alone, and the chord recorder records a dead key
	/// by its place too, which dispatches with or without this option.
	/// </para>
	/// </remarks>
	public bool MatchDeadKeyByCharacter { get; init; }
}
