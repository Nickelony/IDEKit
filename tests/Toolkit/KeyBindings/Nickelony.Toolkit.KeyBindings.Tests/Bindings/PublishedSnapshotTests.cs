using Microsoft.Extensions.Logging.Abstractions;
using Nickelony.Toolkit.KeyBindings.Testing;

namespace Nickelony.Toolkit.KeyBindings.Tests;

[TestClass]
public sealed class PublishedSnapshotTests
{
	[TestMethod]
	public void WithShortcutText_ReturnsACopyThatSharesTheMapsAndLeavesTheSourceWithoutText()
	{
		PublishedSnapshot source = BuildMaps();

		PublishedSnapshot copy = source.WithShortcutText(KeyDisplayTextFormatter.Default, KeyLayout.UsQwerty);

		Assert.AreNotSame(source, copy);
		Assert.IsEmpty(source.ShortcutTextByCommand);
		Assert.AreSame(source.BindingsByCommand, copy.BindingsByCommand);
		Assert.AreSame(source.CommandsByChord, copy.CommandsByChord);
		Assert.IsNotEmpty(source.CommandsByChordPrefix);
		Assert.AreSame(source.CommandsByChordPrefix, copy.CommandsByChordPrefix);
		Assert.AreSame(source.ShadowedCommandsByChordPrefix, copy.ShadowedCommandsByChordPrefix);
		Assert.AreSame(source.ContextScopedChords, copy.ContextScopedChords);
	}

	[TestMethod]
	public void WithShortcutText_JoinsTheBindingsOfACommandAndSkipsACommandWithoutADispatchingBinding()
	{
		PublishedSnapshot source = BuildMaps();
		IKeyDisplayTextFormatter formatter = KeyDisplayTextFormatter.Default;

		PublishedSnapshot copy = source.WithShortcutText(formatter, KeyLayout.UsQwerty);

		foreach ((string command, IReadOnlyList<KeyChord> bindings) in copy.BindingsByCommand)
		{
			if (bindings.Count == 0)
			{
				Assert.IsFalse(copy.ShortcutTextByCommand.ContainsKey(command));
			}
			else
			{
				Assert.AreEqual(
					string.Join(" / ", bindings.Select(binding => formatter.GetDisplayText(binding, KeyLayout.UsQwerty))),
					copy.ShortcutTextByCommand[command]
				);
			}
		}

		Assert.IsFalse(copy.BindingsByCommand.TryGetValue(TestCommand.Undo, out IReadOnlyList<KeyChord>? undo) && undo.Count > 0);
		Assert.IsFalse(copy.ShortcutTextByCommand.ContainsKey(TestCommand.Undo));
		Assert.IsNotEmpty(copy.ShortcutTextByCommand);
	}

	[TestMethod]
	public void DiffersForCommandsOtherThan_IdenticalSnapshots_ReturnsFalse()
	{
		PublishedSnapshot first = BuildMaps();
		PublishedSnapshot second = BuildMaps();

		Assert.IsFalse(first.DiffersForCommandsOtherThan(second, TestCommand.Save));
	}

	[TestMethod]
	public void DiffersForCommandsOtherThan_OnlyOneCommandDiffers_ReturnsTrueUnlessThatCommandIsExcluded()
	{
		PublishedSnapshot before = BuildMaps(new KeyBindingOverrides());
		PublishedSnapshot after = BuildMaps(OverrideOf(TestCommand.Undo, Ctrl(KeyCode.U)));

		Assert.IsTrue(before.DiffersForCommandsOtherThan(after, TestCommand.Save));
		Assert.IsFalse(before.DiffersForCommandsOtherThan(after, TestCommand.Undo));
	}

	[TestMethod]
	public void DiffersForCommandsOtherThan_ACommandKeepsItsChordsInAnotherOrder_ReturnsTrue()
	{
		PublishedSnapshot before = BuildMaps(OverrideOf(TestCommand.Undo, Ctrl(KeyCode.U), Ctrl(KeyCode.I)));
		PublishedSnapshot after = BuildMaps(OverrideOf(TestCommand.Undo, Ctrl(KeyCode.I), Ctrl(KeyCode.U)));

		Assert.IsTrue(before.DiffersForCommandsOtherThan(after, TestCommand.Save));
		Assert.IsFalse(before.DiffersForCommandsOtherThan(after, TestCommand.Undo));
	}

	private static KeyChord Ctrl(KeyCode key) => new(new KeyStroke(key, KeyModifiers.Control));

	private static KeyBindingOverrides OverrideOf(string command, params KeyChord[] chords)
	{
		var overrides = new KeyBindingOverrides();

		overrides.Entries.Add(KeyBindingOverrideCodec.CreateEntry(command.ToString(), chords));

		return overrides;
	}

	private static PublishedSnapshot BuildMaps()
	{
		// Save binds a two-stroke chord, so the prefix set is not empty; Undo is unbound, so it has no dispatching binding.
		var overrides = new KeyBindingOverrides();

		overrides.Entries.Add(
			KeyBindingOverrideCodec.CreateEntry(
				nameof(TestCommand.Save),
				[new KeyChord(new KeyStroke(KeyCode.Q, KeyModifiers.Control), new KeyStroke(KeyCode.W, KeyModifiers.Control))]
			)
		);

		overrides.Entries.Add(KeyBindingOverrideCodec.CreateEntry(nameof(TestCommand.Undo), []));

		return BuildMaps(overrides);
	}

	private static PublishedSnapshot BuildMaps(KeyBindingOverrides overrides)
	{
		var builder = new KeyBindingMapBuilder(
			catalog: KeyBindingTestHelpers.CreateCatalog(),
			logger: NullLogger.Instance,
			displayTextFormatter: KeyDisplayTextFormatter.Default,
			overrideCodec: new KeyBindingOverrideCodec(NullLogger.Instance)
		);

		KeyBindingMapBuilder.MapBuildResult result = builder.Build(overrides, logDiagnostics: false);

		Assert.IsTrue(result.Succeeded, result.Reason);
		Assert.IsNotNull(result.Maps);

		return result.Maps;
	}
}
