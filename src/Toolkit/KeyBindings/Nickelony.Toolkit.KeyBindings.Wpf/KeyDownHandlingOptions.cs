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

	/// <summary>Indicates whether events raised by an auto-repeating (held) key are ignored.</summary>
	/// <remarks>
	/// Defaults to <see langword="true"/>, so a held key runs its command once. Set to <see langword="false"/>
	/// for commands that are meant to repeat, such as a caret movement.
	/// </remarks>
	public bool IgnoreAutoRepeat { get; init; } = true;

	/// <summary>
	/// Indicates whether the repeat of a key press that <see cref="KeyBindingDispatcherExtensions.HandleKeyDown"/>
	/// consumed is consumed too.
	/// </summary>
	/// <remarks>
	/// Defaults to <see langword="true"/>: an ignored repeat reports the outcome of the press it repeats,
	/// so a host that marks the event handled for every outcome but <see cref="KeyStrokeDispatchOutcome.NotHandled"/>
	/// keeps the repeat from a focused control that binds the same gesture. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/KeyBindingsGuide.md#altgr-and-auto-repeat">guide</see>
	/// lists the cases.
	/// </remarks>
	public bool ConsumeRepeatOfConsumedPress { get; init; } = true;

	/// <summary>Indicates whether AltGr strokes are ignored.</summary>
	/// <remarks>
	/// Defaults to <see langword="true"/>, because an AltGr stroke types a character and must not match
	/// a Ctrl+Alt binding. Set to <see langword="false"/> on a host that binds Ctrl+Alt deliberately.
	/// <see cref="KeyEventArgsExtensions.IsAltGr"/> describes the detection.
	/// </remarks>
	public bool IgnoreAltGr { get; init; } = true;
}
