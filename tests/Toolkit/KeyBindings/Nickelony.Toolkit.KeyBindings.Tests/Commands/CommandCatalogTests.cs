using Nickelony.Toolkit.KeyBindings.Testing;

namespace Nickelony.Toolkit.KeyBindings.Tests;

[TestClass]
public sealed class CommandCatalogTests
{
	private static CommandDescriptor CreateDescriptor(string commandId, params KeyChord[] bindings) =>
		new(commandId, remappingPolicy: CommandRemappingPolicy.Remappable, defaultBindings: bindings);

	[TestMethod]
	public void Constructor_ValidDescriptors_ExposesThem()
	{
		var catalog = new CommandCatalog([
			CreateDescriptor(TestCommand.Save, new KeyStroke(KeyCode.S, KeyModifiers.Control)),
			CreateDescriptor(TestCommand.Undo, new KeyStroke(KeyCode.Z, KeyModifiers.Control)),
		]);

		Assert.HasCount(2, catalog.Descriptors);
		Assert.IsTrue(catalog.TryGetDescriptor(TestCommand.Save, out CommandDescriptor? descriptor));
		Assert.AreEqual(TestCommand.Save, descriptor.CommandId);
	}

	[TestMethod]
	public void Descriptors_ListsTheDescriptorsInTheOrderTheConstructorReceivedThem()
	{
		var catalog = new CommandCatalog([
			CreateDescriptor(TestCommand.Exit),
			CreateDescriptor(TestCommand.NewFile),
			CreateDescriptor(TestCommand.Save),
		]);

		Assert.AreSequenceEqual(
			[TestCommand.Exit, TestCommand.NewFile, TestCommand.Save],
			[.. catalog.Descriptors.Select(descriptor => descriptor.CommandId)]
		);
	}

	[TestMethod]
	public void Constructor_DuplicateCommand_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			new CommandCatalog([
				new CommandDescriptor(TestCommand.Save, CommandRemappingPolicy.Remappable),
				new CommandDescriptor(TestCommand.Save, CommandRemappingPolicy.Remappable),
			])
		);
	}

	[TestMethod]
	public void Constructor_IdsThatDifferOnlyByCase_AreDifferentCommands()
	{
		var catalog = new CommandCatalog([
			new CommandDescriptor("editor.save", CommandRemappingPolicy.Remappable),
			new CommandDescriptor("Editor.Save", CommandRemappingPolicy.Remappable),
		]);

		Assert.HasCount(2, catalog.Descriptors);
		Assert.IsTrue(catalog.TryGetDescriptor("Editor.Save", out CommandDescriptor? descriptor));
		Assert.AreEqual("Editor.Save", descriptor.CommandId);
		Assert.IsFalse(catalog.TryGetDescriptor("EDITOR.SAVE", out _));
	}

	[TestMethod]
	public void Constructor_DuplicateDefaultBinding_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			new CommandCatalog([
				new CommandDescriptor(
					TestCommand.Save,
					CommandRemappingPolicy.Remappable,
					new KeyStroke(KeyCode.S, KeyModifiers.Control)
				),

				new CommandDescriptor(
					TestCommand.Undo,
					CommandRemappingPolicy.Remappable,
					new KeyStroke(KeyCode.S, KeyModifiers.Control)
				),
			])
		);
	}

	[TestMethod]
	public void Constructor_NullEntry_Throws() => Assert.ThrowsExactly<ArgumentException>(() => new CommandCatalog([null!]));

	[TestMethod]
	public void Constructor_PrefixOfAnotherDefaultBinding_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			new CommandCatalog([
				new CommandDescriptor(
					TestCommand.Save,
					CommandRemappingPolicy.Remappable,
					new KeyStroke(KeyCode.K, KeyModifiers.Control)
				),

				new CommandDescriptor(
					TestCommand.SaveAll,
					CommandRemappingPolicy.Remappable,
					new KeyChord(new KeyStroke(KeyCode.K, KeyModifiers.Control), new KeyStroke(KeyCode.S, KeyModifiers.Control))
				),
			])
		);
	}

	[TestMethod]
	public void Constructor_ChordsSharingAnUnboundPrefix_AreAccepted()
	{
		// Control+K is bound to nobody, so both chords can dispatch; sharing an unbound prefix is the
		// whole point of chords.
		var catalog = new CommandCatalog([
			new CommandDescriptor(
				TestCommand.Save,
				CommandRemappingPolicy.Remappable,
				new KeyChord(new KeyStroke(KeyCode.K, KeyModifiers.Control), new KeyStroke(KeyCode.S, KeyModifiers.Control))
			),

			new CommandDescriptor(
				TestCommand.Find,
				CommandRemappingPolicy.Remappable,
				new KeyChord(new KeyStroke(KeyCode.K, KeyModifiers.Control), new KeyStroke(KeyCode.F, KeyModifiers.Control))
			),
		]);

		Assert.HasCount(2, catalog.Descriptors);
	}

	[TestMethod]
	public void TryGetDescriptor_UncatalogedCommand_ReturnsFalse()
	{
		var catalog = new CommandCatalog([CreateDescriptor(TestCommand.Save, new KeyStroke(KeyCode.S, KeyModifiers.Control))]);

		Assert.IsFalse(catalog.TryGetDescriptor(TestCommand.None, out CommandDescriptor? descriptor));
		Assert.IsNull(descriptor);
	}

	[TestMethod]
	public void TryGetDescriptor_NullId_Throws()
	{
		var catalog = new CommandCatalog([]);

		Assert.ThrowsExactly<ArgumentNullException>(() => catalog.TryGetDescriptor(null!, out _));
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("   ")]
	public void TryGetDescriptor_EmptyOrWhitespaceId_ReturnsFalse(string commandId)
	{
		var catalog = new CommandCatalog([CreateDescriptor(TestCommand.Save)]);

		Assert.IsFalse(catalog.TryGetDescriptor(commandId, out CommandDescriptor? descriptor));
		Assert.IsNull(descriptor);
	}

	// ---- FindUnknownCommands ----

	[TestMethod]
	public void FindUnknownCommands_EveryCommandKnown_ReturnsAnEmptyList()
	{
		var catalog = new CommandCatalog([CreateDescriptor(TestCommand.Save), CreateDescriptor(TestCommand.Undo)]);

		Assert.IsEmpty(catalog.FindUnknownCommands([TestCommand.Undo, TestCommand.Save, TestCommand.Build]));
	}

	[TestMethod]
	public void FindUnknownCommands_EmptyCatalog_ReturnsAnEmptyList()
	{
		var catalog = new CommandCatalog([]);

		Assert.IsEmpty(catalog.FindUnknownCommands([]));
		Assert.IsEmpty(catalog.FindUnknownCommands([TestCommand.Save]));
	}

	[TestMethod]
	public void FindUnknownCommands_AnIdWithNoMatch_IsReturned()
	{
		var catalog = new CommandCatalog([CreateDescriptor(TestCommand.Save), CreateDescriptor("file.sav")]);

		Assert.AreSequenceEqual(["file.sav"], [.. catalog.FindUnknownCommands([TestCommand.Save, "file.save"])]);
	}

	[TestMethod]
	public void FindUnknownCommands_NoKnownIds_ReturnsEveryCommandInCatalogOrder()
	{
		var catalog = new CommandCatalog([
			CreateDescriptor(TestCommand.Exit),
			CreateDescriptor(TestCommand.NewFile),
			CreateDescriptor(TestCommand.Save),
		]);

		Assert.AreSequenceEqual([TestCommand.Exit, TestCommand.NewFile, TestCommand.Save], [.. catalog.FindUnknownCommands([])]);
	}

	[TestMethod]
	public void FindUnknownCommands_DuplicateKnownIds_ChangeNothing()
	{
		var catalog = new CommandCatalog([CreateDescriptor(TestCommand.Save), CreateDescriptor(TestCommand.Undo), CreateDescriptor(TestCommand.Redo)]);

		IReadOnlyList<string> unknown = catalog.FindUnknownCommands([TestCommand.Save, TestCommand.Save, TestCommand.Save, TestCommand.Build, TestCommand.Build]);

		Assert.AreSequenceEqual([TestCommand.Undo, TestCommand.Redo], [.. unknown]);
	}

	[TestMethod]
	public void FindUnknownCommands_ComparesIdsOrdinally()
	{
		var catalog = new CommandCatalog([CreateDescriptor("Editor.Save")]);

		Assert.AreSequenceEqual(["Editor.Save"], [.. catalog.FindUnknownCommands(["editor.save", "EDITOR.SAVE"])]);
	}

	[TestMethod]
	public void FindUnknownCommands_ACommandWithoutDefaultBindings_IsStillChecked()
	{
		var catalog = new CommandCatalog([CreateDescriptor(TestCommand.Save, new KeyStroke(KeyCode.S, KeyModifiers.Control)), CreateDescriptor(TestCommand.Build)]);

		Assert.AreSequenceEqual([TestCommand.Build], [.. catalog.FindUnknownCommands([TestCommand.Save])]);
	}

	[TestMethod]
	public void FindUnknownCommands_ReadsALazySequenceOnce()
	{
		var catalog = new CommandCatalog([CreateDescriptor(TestCommand.Save), CreateDescriptor(TestCommand.Undo)]);
		int enumerations = 0;

		IEnumerable<string> Known()
		{
			enumerations++;

			yield return TestCommand.Save;
		}

		Assert.AreSequenceEqual([TestCommand.Undo], [.. catalog.FindUnknownCommands(Known())]);
		Assert.AreEqual(1, enumerations);
	}

	[TestMethod]
	public void FindUnknownCommands_NullKnownIds_Throws()
	{
		var catalog = new CommandCatalog([CreateDescriptor(TestCommand.Save)]);

		Assert.ThrowsExactly<ArgumentNullException>(() => catalog.FindUnknownCommands(null!));
	}

	// ---- Contexts ----

	private static CommandDescriptor CreateContextDescriptor(string commandId, string? context, params KeyChord[] bindings)
	{
		return new(commandId, remappingPolicy: CommandRemappingPolicy.Remappable, defaultBindings: bindings)
		{
			Context = context,
		};
	}

	[TestMethod]
	public void Constructor_SameChordInDifferentContexts_IsAccepted()
	{
		var catalog = new CommandCatalog([
			CreateContextDescriptor(TestCommand.Build, "geometry", new KeyStroke(KeyCode.E, KeyModifiers.None)),
			CreateContextDescriptor(TestCommand.Find, "texture", new KeyStroke(KeyCode.E, KeyModifiers.None)),
		]);

		Assert.HasCount(2, catalog.Descriptors);
	}

	[TestMethod]
	public void Constructor_SameChordInTheSameContext_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			new CommandCatalog([
				CreateContextDescriptor(TestCommand.Build, "geometry", new KeyStroke(KeyCode.E, KeyModifiers.None)),
				CreateContextDescriptor(TestCommand.Find, "geometry", new KeyStroke(KeyCode.E, KeyModifiers.None)),
			])
		);
	}

	[TestMethod]
	public void Constructor_SameChordAlwaysAndScoped_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			new CommandCatalog([
				CreateContextDescriptor(TestCommand.Build, null, new KeyStroke(KeyCode.E, KeyModifiers.None)),
				CreateContextDescriptor(TestCommand.Find, "texture", new KeyStroke(KeyCode.E, KeyModifiers.None)),
			])
		);
	}

	[TestMethod]
	public void Constructor_ScopedChordAndAlwaysChordWithTheSameStroke_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			new CommandCatalog([
				CreateContextDescriptor(TestCommand.Build, "texture", new KeyStroke(KeyCode.E, KeyModifiers.None)),
				CreateContextDescriptor(TestCommand.Find, null, new KeyStroke(KeyCode.E, KeyModifiers.None)),
			])
		);
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("   ")]
	public void Constructor_EmptyContextToken_Throws(string context)
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			new CommandCatalog([CreateContextDescriptor(TestCommand.Build, context, new KeyStroke(KeyCode.E, KeyModifiers.None))])
		);
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("   ")]
	public void Constructor_EmptyTitle_Throws(string title)
	{
		var descriptor = new CommandDescriptor(TestCommand.Save, CommandRemappingPolicy.Remappable)
		{
			Title = title,
		};

		Assert.ThrowsExactly<ArgumentException>(() => new CommandCatalog([descriptor]));
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("   ")]
	public void Constructor_EmptyCategory_Throws(string category)
	{
		var descriptor = new CommandDescriptor(TestCommand.Save, CommandRemappingPolicy.Remappable)
		{
			Category = category,
		};

		Assert.ThrowsExactly<ArgumentException>(() => new CommandCatalog([descriptor]));
	}

	[TestMethod]
	public void Constructor_TitleAndCategory_AreCatalogedWithTheDescriptor()
	{
		var catalog = new CommandCatalog([
			new CommandDescriptor(TestCommand.Save, CommandRemappingPolicy.Remappable)
			{
				Title = "Save File",
				Category = "File",
			},
		]);

		Assert.IsTrue(catalog.TryGetDescriptor(TestCommand.Save, out CommandDescriptor? descriptor));
		Assert.AreEqual("Save File", descriptor.Title);
		Assert.AreEqual("File", descriptor.Category);
	}

	[TestMethod]
	public void Constructor_PrefixOfAChordInTheSameContext_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			new CommandCatalog([
				CreateContextDescriptor(TestCommand.Save, "geometry", new KeyStroke(KeyCode.K, KeyModifiers.Control)),

				CreateContextDescriptor(
					TestCommand.SaveAll,
					"geometry",
					new KeyChord(new KeyStroke(KeyCode.K, KeyModifiers.Control), new KeyStroke(KeyCode.S, KeyModifiers.Control))
				),
			])
		);
	}

	[TestMethod]
	public void Constructor_PrefixOfAChordInAnotherContext_IsAccepted()
	{
		var catalog = new CommandCatalog([
			CreateContextDescriptor(TestCommand.Save, "geometry", new KeyStroke(KeyCode.K, KeyModifiers.Control)),

			CreateContextDescriptor(
				TestCommand.SaveAll,
				"texture",
				new KeyChord(new KeyStroke(KeyCode.K, KeyModifiers.Control), new KeyStroke(KeyCode.S, KeyModifiers.Control))
			),
		]);

		Assert.HasCount(2, catalog.Descriptors);
	}

	[TestMethod]
	public void Constructor_PrefixOfAnAlwaysActiveChord_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			new CommandCatalog([
				CreateContextDescriptor(TestCommand.Save, "geometry", new KeyStroke(KeyCode.K, KeyModifiers.Control)),

				CreateContextDescriptor(
					TestCommand.SaveAll,
					null,
					new KeyChord(new KeyStroke(KeyCode.K, KeyModifiers.Control), new KeyStroke(KeyCode.S, KeyModifiers.Control))
				),
			])
		);
	}

	[TestMethod]
	public void Constructor_AlwaysActiveChordThatIsAPrefixOfAScopedChord_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			new CommandCatalog([
				CreateContextDescriptor(TestCommand.Save, null, new KeyStroke(KeyCode.K, KeyModifiers.Control)),

				CreateContextDescriptor(
					TestCommand.SaveAll,
					"geometry",
					new KeyChord(new KeyStroke(KeyCode.K, KeyModifiers.Control), new KeyStroke(KeyCode.S, KeyModifiers.Control))
				),
			])
		);
	}
}
