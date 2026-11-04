using Nickelony.Toolkit.KeyBindings.OverrideEntries;
using Nickelony.Toolkit.KeyBindings.Testing;
using static Nickelony.Toolkit.KeyBindings.Testing.KeyBindingTestHelpers;

namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>Holds the shared catalog, service, and single-stroke fixtures for the KeyBindingService test partials.</summary>
[TestClass]
public sealed partial class KeyBindingServiceTests
{
	private static KeyBindingCatalog CreateReplacementCatalog()
	{
		return new KeyBindingCatalog([
			new KeyBindingDescriptor(
				TestCommand.Save,
				KeyBindingRemappingPolicy.Remappable,
				new KeyStroke(KeyCode.S, KeyModifiers.Control)
			),

			new KeyBindingDescriptor(
				TestCommand.Undo,
				KeyBindingRemappingPolicy.Remappable,
				new KeyStroke(KeyCode.Z, KeyModifiers.Control),
				new KeyStroke(KeyCode.U, KeyModifiers.Control)
			),

			new KeyBindingDescriptor(
				TestCommand.Redo,
				KeyBindingRemappingPolicy.Remappable,
				new KeyStroke(KeyCode.Y, KeyModifiers.Control)
			),
		]);
	}

	private static KeyBindingService CreateReplacementService(
		KeyBindingOverrides? overrides = null,
		Func<KeyBindingOverrides, bool>? saveOverrides = null
	) => CreateService(overrides, saveOverrides, catalog: CreateReplacementCatalog());

	private static KeyBindingOverrideChord SingleStroke(string keyName, KeyModifiers modifiers) =>
		new() { Strokes = [new KeyBindingOverrideStroke { KeyName = keyName, Modifiers = (int)modifiers }] };

	private sealed class SuffixFormatter : IKeyDisplayTextFormatter
	{
		public string Suffix { get; set; } = string.Empty;

		public string GetDisplayText(KeyStroke keyStroke) => KeyDisplayTextFormatter.Default.GetDisplayText(keyStroke) + Suffix;

		public string GetDisplayText(KeyChord keyChord) => KeyDisplayTextFormatter.Default.GetDisplayText(keyChord) + Suffix;
	}

	private sealed class BracketFormatter : IKeyDisplayTextFormatter
	{
		public string GetDisplayText(KeyStroke keyStroke) => $"[{keyStroke.Key}]";
		public string GetDisplayText(KeyChord keyChord) => string.Join(' ', keyChord.Strokes.ToArray().Select(GetDisplayText));
	}
}
