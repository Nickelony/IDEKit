using Microsoft.Extensions.Logging;
using Nickelony.Toolkit.KeyBindings.OverrideEntries;

namespace Nickelony.Toolkit.KeyBindings.Testing;

/// <summary>Builds the catalogs, overrides, services, and dispatchers shared by the key binding test suites.</summary>
internal static class KeyBindingTestHelpers
{
	/// <summary>The context token the helpers scope geometry-mode commands to.</summary>
	internal const string GeometryContext = "geometry";

	/// <summary>The context token the helpers scope texture-mode commands to.</summary>
	internal const string TextureContext = "texture";

	internal static KeyBindingCatalog CreateCatalog()
	{
		return new KeyBindingCatalog([
			new KeyBindingDescriptor(TestCommand.NewFile, KeyBindingRemappingPolicy.Remappable, new KeyStroke(KeyCode.N, KeyModifiers.Control)),
			new KeyBindingDescriptor(TestCommand.Save, KeyBindingRemappingPolicy.Remappable, new KeyStroke(KeyCode.S, KeyModifiers.Control)),

			new KeyBindingDescriptor(
				TestCommand.SaveAll,
				KeyBindingRemappingPolicy.Remappable,
				new KeyStroke(KeyCode.S, KeyModifiers.Control | KeyModifiers.Shift)
			),

			new KeyBindingDescriptor(TestCommand.Build, KeyBindingRemappingPolicy.Remappable, new KeyStroke(KeyCode.F9, KeyModifiers.None)),
			new KeyBindingDescriptor(TestCommand.Undo, KeyBindingRemappingPolicy.Remappable, new KeyStroke(KeyCode.Z, KeyModifiers.Control)),
			new KeyBindingDescriptor(TestCommand.Redo, KeyBindingRemappingPolicy.HostManaged, new KeyStroke(KeyCode.Y, KeyModifiers.Control)),
			new KeyBindingDescriptor(TestCommand.Exit, KeyBindingRemappingPolicy.HostReserved, new KeyStroke(KeyCode.F4, KeyModifiers.Alt)),

			new KeyBindingDescriptor(
				TestCommand.Find,
				KeyBindingRemappingPolicy.Remappable,
				new KeyStroke(KeyCode.F, KeyModifiers.Control),
				new KeyStroke(KeyCode.H, KeyModifiers.Control)
			),

			new KeyBindingDescriptor(TestCommand.GoToDefinition, KeyBindingRemappingPolicy.Remappable, new KeyStroke(KeyCode.F12, KeyModifiers.None)),
		]);
	}

	internal static KeyBindingOverrides CreateOverrides(string commandId, params (string KeyName, int Modifiers)[] bindings)
	{
		var overrides = new KeyBindingOverrides();

		overrides.Entries.Add(
			new KeyBindingOverrideEntry
			{
				CommandId = commandId,
				Bindings = [.. bindings.Select(binding => CreateBinding([(binding.KeyName, binding.Modifiers)]))],
			}
		);

		return overrides;
	}

	/// <summary>Builds an overrides document whose entry declares one stroke with the persisted modifier text as given.</summary>
	internal static KeyBindingOverrides CreateOverridesWithModifierText(string commandId, string keyName, string modifierText)
	{
		var overrides = new KeyBindingOverrides();

		overrides.Entries.Add(
			new KeyBindingOverrideEntry
			{
				CommandId = commandId,
				Bindings = [new KeyBindingOverrideChord { Strokes = [new KeyBindingOverrideStroke { KeyName = keyName, Modifiers = modifierText }] }],
			}
		);

		return overrides;
	}

	/// <summary>
	/// Builds an overrides document whose entry declares the supplied chords, each one an ordered stroke sequence
	/// of <c>(KeyName, Modifiers)</c> pairs.
	/// </summary>
	internal static KeyBindingOverrides CreateChordOverrides(string commandId, params (string KeyName, int Modifiers)[][] chords)
	{
		var overrides = new KeyBindingOverrides();

		overrides.Entries.Add(new KeyBindingOverrideEntry { CommandId = commandId, Bindings = [.. chords.Select(CreateBinding)] });

		return overrides;
	}

	private static KeyBindingOverrideChord CreateBinding((string KeyName, int Modifiers)[] strokes)
	{
		return new KeyBindingOverrideChord
		{
			Strokes =
			[
				.. strokes.Select(stroke => new KeyBindingOverrideStroke
				{
					KeyName = stroke.KeyName,
					Modifiers = ModifiersText((KeyModifiers)stroke.Modifiers),
				}),
			],
		};
	}

	/// <summary>Writes a modifier combination as the persisted text of a stroke: the flag names, or empty for none.</summary>
	internal static string ModifiersText(KeyModifiers modifiers) => modifiers == KeyModifiers.None ? string.Empty : modifiers.ToString();

	internal static KeyBindingServiceOptions CreateOptions(IKeyDisplayTextFormatter? displayTextFormatter = null)
	{
		return displayTextFormatter is null
			? KeyBindingServiceOptions.Default
			: KeyBindingServiceOptions.Default with
			{
				DisplayTextFormatter = displayTextFormatter,
			};
	}

	/// <summary>Creates a service over a store that completes at once, so the wait for the load cannot block.</summary>
	internal static KeyBindingService CreateService(
		KeyBindingOverrides? overrides = null,
		Func<KeyBindingOverrides, bool>? saveOverrides = null,
		ILogger? logger = null,
		IKeyDisplayTextFormatter? displayTextFormatter = null,
		KeyBindingCatalog? catalog = null
	)
	{
		return KeyBindingService
			.CreateAsync(
				catalog: catalog ?? CreateCatalog(),
				overridesStore: new RecordingOverrideStore(overrides, saveOverrides),
				options: CreateOptions(displayTextFormatter),
				logger
			)
			.GetAwaiter()
			.GetResult();
	}

	/// <summary>
	/// Builds a catalog whose bindings include two chords that share the <c>Control+K</c> prefix,
	/// which no other catalog binds.
	/// </summary>
	internal static KeyBindingCatalog CreateChordCatalog()
	{
		return new KeyBindingCatalog([
			new KeyBindingDescriptor(TestCommand.Save, KeyBindingRemappingPolicy.Remappable, new KeyStroke(KeyCode.S, KeyModifiers.Control)),

			new KeyBindingDescriptor(
				TestCommand.SaveAll,
				KeyBindingRemappingPolicy.Remappable,
				new KeyChord(new KeyStroke(KeyCode.K, KeyModifiers.Control), new KeyStroke(KeyCode.S, KeyModifiers.Control))
			),

			new KeyBindingDescriptor(
				TestCommand.Find,
				KeyBindingRemappingPolicy.Remappable,
				new KeyChord(new KeyStroke(KeyCode.K, KeyModifiers.Control), new KeyStroke(KeyCode.F, KeyModifiers.Control))
			),

			new KeyBindingDescriptor(TestCommand.Undo, KeyBindingRemappingPolicy.Remappable, new KeyStroke(KeyCode.Z, KeyModifiers.Control)),
			new KeyBindingDescriptor(TestCommand.Build, KeyBindingRemappingPolicy.Remappable, new KeyStroke(KeyCode.F9, KeyModifiers.None)),
		]);
	}

	/// <summary>
	/// Builds a catalog whose chords repeat a stroke: <c>Control+K, Control+K</c> (Find)
	/// beside <c>Control+K, Control+S</c> (SaveAll), which share the <c>Control+K</c> prefix,
	/// and <c>A, A, A</c> (Build), plus the single stroke <c>Control+Z</c> (Undo).
	/// </summary>
	internal static KeyBindingCatalog CreateRepeatedStrokeCatalog()
	{
		var control = new KeyStroke(KeyCode.K, KeyModifiers.Control);
		var a = new KeyStroke(KeyCode.A, KeyModifiers.None);

		return new KeyBindingCatalog([
			new KeyBindingDescriptor(TestCommand.Find, KeyBindingRemappingPolicy.Remappable, new KeyChord(control, control)),

			new KeyBindingDescriptor(
				TestCommand.SaveAll,
				KeyBindingRemappingPolicy.Remappable,
				new KeyChord(control, new KeyStroke(KeyCode.S, KeyModifiers.Control))
			),

			new KeyBindingDescriptor(TestCommand.Build, KeyBindingRemappingPolicy.Remappable, new KeyChord(a, a, a)),
			new KeyBindingDescriptor(TestCommand.Undo, KeyBindingRemappingPolicy.Remappable, new KeyStroke(KeyCode.Z, KeyModifiers.Control)),
		]);
	}

	internal static KeyBindingService CreateRepeatedStrokeService(KeyBindingOverrides? overrides = null) =>
		CreateService(overrides, catalog: CreateRepeatedStrokeCatalog());

	internal static KeyBindingService CreateChordService(
		KeyBindingOverrides? overrides = null,
		Func<KeyBindingOverrides, bool>? saveOverrides = null,
		ILogger? logger = null,
		IKeyDisplayTextFormatter? displayTextFormatter = null
	)
	{
		return CreateService(overrides, saveOverrides, logger, displayTextFormatter, catalog: CreateChordCatalog());
	}

	/// <summary>
	/// Builds a catalog whose bindings are scoped to host contexts: <c>E</c> builds in the <c>geometry</c> context
	/// and finds in the <c>texture</c> context, while <c>Control+S</c> and <c>Control+Z</c> are always active.
	/// </summary>
	internal static KeyBindingCatalog CreateContextCatalog()
	{
		return new KeyBindingCatalog([
			new KeyBindingDescriptor(TestCommand.Build, KeyBindingRemappingPolicy.Remappable, new KeyStroke(KeyCode.E, KeyModifiers.None))
			{
				Context = GeometryContext,
			},

			new KeyBindingDescriptor(TestCommand.Find, KeyBindingRemappingPolicy.Remappable, new KeyStroke(KeyCode.E, KeyModifiers.None))
			{
				Context = TextureContext,
			},

			new KeyBindingDescriptor(TestCommand.Save, KeyBindingRemappingPolicy.Remappable, new KeyStroke(KeyCode.S, KeyModifiers.Control)),
			new KeyBindingDescriptor(TestCommand.Undo, KeyBindingRemappingPolicy.Remappable, new KeyStroke(KeyCode.Z, KeyModifiers.Control)),
		]);
	}

	internal static KeyBindingService CreateContextService(
		KeyBindingOverrides? overrides = null,
		Func<KeyBindingOverrides, bool>? saveOverrides = null,
		ILogger? logger = null,
		IKeyDisplayTextFormatter? displayTextFormatter = null
	)
	{
		return CreateService(overrides, saveOverrides, logger, displayTextFormatter, catalog: CreateContextCatalog());
	}

	/// <summary>
	/// Builds a service that binds the same chord to different commands in two contexts, so a chord started
	/// in one context cannot silently complete in the other, and binds <c>F9</c> in the <c>geometry</c> context alone.
	/// </summary>
	internal static KeyBindingService CreateModeChordService()
	{
		var chord = new KeyChord(new KeyStroke(KeyCode.K, KeyModifiers.Control), new KeyStroke(KeyCode.S, KeyModifiers.Control));

		return CreateService(
			catalog: new KeyBindingCatalog([
				new KeyBindingDescriptor(TestCommand.SaveAll, KeyBindingRemappingPolicy.Remappable, chord) { Context = GeometryContext },
				new KeyBindingDescriptor(TestCommand.Find, KeyBindingRemappingPolicy.Remappable, chord) { Context = TextureContext },

				new KeyBindingDescriptor(TestCommand.Build, KeyBindingRemappingPolicy.Remappable, new KeyStroke(KeyCode.F9, KeyModifiers.None))
				{
					Context = GeometryContext,
				},
			])
		);
	}

	/// <summary>
	/// Builds a service in which <c>Control+K, Control+S</c>
	/// is the always-active chord of SaveAll, and the override of Find, a geometry command, takes the same chord,
	/// so the chord resolves to Find in geometry and to SaveAll in every other context. SaveAll also owns
	/// <c>Control+K, Control+T</c> when <paramref name="saveAllKeepsASecondChord"/> is <see langword="true"/>.
	/// When <paramref name="repeatsTheStroke"/> is <see langword="true"/>, the shadowed chord
	/// is <c>Control+K, Control+K</c>.
	/// </summary>
	internal static KeyBindingService CreateShadowedChordService(bool saveAllKeepsASecondChord = false, bool repeatsTheStroke = false)
	{
		var prefix = new KeyStroke(KeyCode.K, KeyModifiers.Control);

		KeyStroke second = repeatsTheStroke ? prefix : new KeyStroke(KeyCode.S, KeyModifiers.Control);

		var shadowedChord = new KeyChord(prefix, second);
		int control = (int)KeyModifiers.Control;

		KeyChord[] saveAllChords = saveAllKeepsASecondChord
			? [shadowedChord, new KeyChord(prefix, new KeyStroke(KeyCode.T, KeyModifiers.Control))]
			: [shadowedChord];

		var catalog = new KeyBindingCatalog([
			new KeyBindingDescriptor(TestCommand.SaveAll, KeyBindingRemappingPolicy.Remappable, saveAllChords),

			new KeyBindingDescriptor(TestCommand.Find, KeyBindingRemappingPolicy.Remappable, new KeyStroke(KeyCode.F, KeyModifiers.Control))
			{
				Context = GeometryContext,
			},

			new KeyBindingDescriptor(TestCommand.Build, KeyBindingRemappingPolicy.Remappable, new KeyStroke(KeyCode.B, KeyModifiers.Control))
			{
				Context = TextureContext,
			},
		]);

		return CreateService(CreateChordOverrides(TestCommand.Find, [("K", control), (second.Key.ToString(), control)]), catalog: catalog);
	}

	/// <summary>
	/// Builds a service that binds a single <c>Control</c>-modified stroke to <see cref="TestCommand.Build"/>
	/// in one context, so a context that must not steal a chord continuation has something of its own to run.
	/// </summary>
	internal static KeyBindingService CreateContextSingleStrokeService(KeyCode key, string context)
	{
		var catalog = new KeyBindingCatalog([
			new KeyBindingDescriptor(TestCommand.Build, KeyBindingRemappingPolicy.Remappable, new KeyStroke(key, KeyModifiers.Control))
			{
				Context = context,
			},
		]);

		return CreateService(catalog: catalog);
	}

	internal static (KeyBindingDispatcher Dispatcher, List<string> Ran, List<string> Checked) CreateDispatcher(
		KeyBindingService? service = null,
		Func<string, bool>? canRun = null,
		Action<string>? run = null
	)
	{
		service ??= CreateService();

		var ran = new List<string>();
		var checkedCommands = new List<string>();

		var dispatcher = new KeyBindingDispatcher(
			service,

			new KeyBindingDispatcherHooks(
				command =>
				{
					checkedCommands.Add(command);
					return canRun?.Invoke(command) ?? true;
				},

				run ?? ran.Add
			)
		);

		return (dispatcher, ran, checkedCommands);
	}
}
