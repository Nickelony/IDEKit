namespace Nickelony.Toolkit.KeyBindings.Avalonia;

/// <summary>
/// Controls which Avalonia key-down events <see cref="KeyBindingDispatcherExtensions.HandleKeyDown"/> dispatches to the bound command.
/// </summary>
/// <remarks>
/// The options only filter <em>which</em> events are considered; an event that another handler already marked handled is never dispatched,
/// whatever the options say. They carry no auto-repeat filter, because Avalonia reports no repeat flag: pass a <see cref="KeyRepeatGate"/>
/// to <see cref="KeyBindingDispatcherExtensions.HandleKeyDown"/> to ignore a held key.
/// </remarks>
public sealed record KeyDownHandlingOptions
{
	/// <summary>The options used when a caller supplies none: every option takes its default.</summary>
	public static KeyDownHandlingOptions Default { get; } = new();

	/// <summary>Indicates whether AltGr strokes are ignored.</summary>
	/// <remarks>
	/// Defaults to <see langword="true"/>: an AltGr stroke types a character on the layouts
	/// that have one, so it must not match a Ctrl+Alt binding; a Ctrl+Alt binding on a key that types no character, such as an F-key, is unaffected.
	/// Set to <see langword="false"/> on a host that binds Ctrl+Alt deliberately and knows its layouts never type a character for it. The filter acts
	/// on Windows only; <see cref="KeyEventArgsExtensions.IsAltGr"/> describes the detection and what it does on Linux and macOS.
	/// </remarks>
	public bool IgnoreAltGr { get; init; } = true;

	/// <summary>
	/// Indicates whether the repeat of a key press that <see cref="KeyBindingDispatcherExtensions.HandleKeyDown"/> consumed is consumed too.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Defaults to <see langword="true"/>: the repeat that the <see cref="KeyRepeatGate"/> ignores reports the outcome
	/// of the press it repeats, so a host that marks the event handled for every outcome but <see cref="KeyStrokeDispatchOutcome.NotHandled"/>
	/// keeps the repeats from the focused control, which may bind the same gesture and would otherwise run its own command on every repeat.
	/// The command does not run again.
	/// </para>
	/// <para>
	/// The repeat of a key whose press reported <see cref="KeyStrokeDispatchOutcome.NotHandled"/> stays not handled, so a held unbound
	/// key still types. The option has no effect without a gate, because every repeat then dispatches like a press.
	/// </para>
	/// </remarks>
	public bool ConsumeRepeatOfConsumedPress { get; init; } = true;
}
