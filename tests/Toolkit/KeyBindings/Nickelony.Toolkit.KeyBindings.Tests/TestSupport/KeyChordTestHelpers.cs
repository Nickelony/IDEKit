using Nickelony.Toolkit.KeyBindings.OverrideEntries;

namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Creates the chords, override entries and override documents that the map builder and conflict detector suites feed
/// their subjects.
/// </summary>
internal static class KeyChordTestHelpers
{
	/// <summary>Creates a one-stroke chord, which holds Control unless the modifiers say otherwise.</summary>
	internal static KeyChord Chord(KeyCode key, KeyModifiers modifiers = KeyModifiers.Control) => new(new KeyStroke(key, modifiers));

	/// <summary>Creates a two-stroke chord whose strokes both hold Control.</summary>
	internal static KeyChord ControlSequence(KeyCode first, KeyCode second) =>
		new(new KeyStroke(first, KeyModifiers.Control), new KeyStroke(second, KeyModifiers.Control));

	/// <summary>Creates the override entry of a command with the given chords.</summary>
	internal static KeyBindingOverrideEntry Entry(string commandId, params KeyChord[] chords) =>
		KeyBindingOverrideCodec.CreateEntry(commandId, chords);

	/// <summary>Creates an override document that holds the given entries.</summary>
	internal static KeyBindingOverrides Overrides(params KeyBindingOverrideEntry[] entries) => new() { Entries = [.. entries] };
}
