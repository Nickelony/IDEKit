namespace Nickelony.Toolkit.KeyBindings.Avalonia;

/// <summary>
/// Controls which Avalonia key-down events <see cref="KeyBindingDispatcherExtensions.HandleKeyDown"/> dispatches to the bound command.
/// </summary>
/// <remarks>
/// The options only filter <em>which</em> events are considered; an event that another handler already marked handled is never dispatched,
/// whatever the options say. They carry no auto-repeat option, because Avalonia reports no repeat flag: pass a <see cref="KeyRepeatGate"/>
/// to <see cref="KeyBindingDispatcherExtensions.HandleKeyDown"/> to ignore a held key.
/// </remarks>
public sealed record KeyDownHandlingOptions
{
	/// <summary>The options used when a caller supplies none: AltGr strokes are ignored.</summary>
	public static KeyDownHandlingOptions Default { get; } = new();

	/// <summary>Indicates whether AltGr strokes are ignored.</summary>
	/// <remarks>
	/// Defaults to <see langword="true"/>: an AltGr stroke types a character on the layouts
	/// that have one, so it must not match a Ctrl+Alt binding; a Ctrl+Alt binding on a key that types no character, such as an F-key, is unaffected.
	/// Set to <see langword="false"/> on a host that binds Ctrl+Alt deliberately and knows its layouts never type a character for it. The filter acts
	/// on Windows only; <see cref="KeyEventArgsExtensions.IsAltGr"/> describes the detection and what it does on Linux and macOS.
	/// </remarks>
	public bool IgnoreAltGr { get; init; } = true;
}
