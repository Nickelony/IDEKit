using Avalonia.Input;

namespace Nickelony.Toolkit.KeyBindings.Avalonia;

/// <summary>
/// Controls which Avalonia key-down events <see cref="KeyBindingDispatcherExtensions.HandleKeyDown"/> dispatches
/// to the bound command.
/// </summary>
/// <remarks>
/// <para>
/// The options only filter <em>which</em> events are considered; an event that another handler already marked
/// handled is never dispatched, whatever the options say. They carry no auto-repeat filter, because Avalonia reports
/// no repeat flag: pass a <see cref="KeyRepeatGate"/> to <see cref="KeyBindingDispatcherExtensions.HandleKeyDown"/>
/// to ignore a held key.
/// </para>
/// <para>
/// A dead key needs no option here. Avalonia on Windows
/// reports the virtual key of a dead key as <see cref="KeyEventArgs.Key"/>, so a dead key
/// matches a binding by character like any other key. Avalonia on X11 reports no key for a dead key, so only a binding
/// by position matches it. Neither backend raises <see cref="Key.DeadCharProcessed"/>, which is why only the WPF
/// adapter has a <c>MatchDeadKeyByCharacter</c> option.
/// </para>
/// </remarks>
public sealed record KeyDownHandlingOptions
{
	/// <summary>The options used when a caller supplies none: every option takes its default.</summary>
	public static KeyDownHandlingOptions Default { get; } = new();

	/// <summary>Whether AltGr strokes are ignored.</summary>
	/// <remarks>
	/// Defaults to <see langword="true"/>, because an AltGr stroke types a character and must not match
	/// a Ctrl+Alt binding. Set to <see langword="false"/> on a host that binds Ctrl+Alt deliberately. The filter acts
	/// on Windows only, and <see cref="KeyEventArgsExtensions.IsAltGr"/> describes the detection.
	/// </remarks>
	public bool IgnoreAltGr { get; init; } = true;

	/// <summary>
	/// Whether the repeat of a key press that <see cref="KeyBindingDispatcherExtensions.HandleKeyDown"/> consumed
	/// is consumed too.
	/// </summary>
	/// <remarks>
	/// Defaults to <see langword="true"/>:
	/// a repeat that the <see cref="KeyRepeatGate"/> ignores reports the outcome of the press it repeats,
	/// so a host that marks the event handled for every outcome but <see cref="KeyStrokeDispatchOutcome.NotHandled"/>
	/// keeps the repeat from a focused control that binds the same gesture. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/KeyBindingsHostingGuide.md#altgr-and-auto-repeat">guide</see>
	/// lists the cases.
	/// </remarks>
	public bool ConsumeRepeatOfConsumedPress { get; init; } = true;
}
