using Nickelony.Toolkit.KeyBindings.Testing;
using static Nickelony.Toolkit.KeyBindings.Testing.KeyBindingTestHelpers;

namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>Covers the read surface: resolution, listings, shortcut text, and prefix probes.</summary>
public partial class KeyBindingServiceTests
{
	[TestMethod]
	public void TryGetCommandId_KnownStrokes_ReturnsCommands()
	{
		KeyBindingService service = CreateService();

		Assert.IsTrue(service.TryGetCommandId(new KeyStroke(KeyCode.S, KeyModifiers.Control), null, out string? saveCommand));
		Assert.AreEqual(TestCommand.Save, saveCommand);

		Assert.IsTrue(service.TryGetCommandId(new KeyStroke(KeyCode.F9, KeyModifiers.None), null, out string? buildCommand));
		Assert.AreEqual(TestCommand.Build, buildCommand);

		Assert.IsTrue(service.TryGetCommandId(new KeyStroke(KeyCode.F4, KeyModifiers.Alt), null, out string? exitCommand));
		Assert.AreEqual(TestCommand.Exit, exitCommand);
	}

	[TestMethod]
	public void TryGetCommandId_DifferentModifiers_ReturnsFalse()
	{
		KeyBindingService service = CreateService();

		Assert.IsFalse(service.TryGetCommandId(new KeyStroke(KeyCode.S, KeyModifiers.None), null, out _));
		Assert.IsFalse(service.TryGetCommandId(new KeyStroke(KeyCode.S, KeyModifiers.Control | KeyModifiers.Alt), null, out _));
		Assert.IsFalse(service.TryGetCommandId(new KeyStroke(KeyCode.A, KeyModifiers.None), null, out _));
	}

	[TestMethod]
	public void TryGetCommandId_SecondaryBinding_Resolves()
	{
		KeyBindingService service = CreateService();

		Assert.IsTrue(service.TryGetCommandId(new KeyStroke(KeyCode.H, KeyModifiers.Control), null, out string? findCommand));
		Assert.AreEqual(TestCommand.Find, findCommand);
	}

	[TestMethod]
	public void GetBindings_UnboundOrUncatalogedCommand_ReturnsEmpty()
	{
		KeyBindingService service = CreateService(CreateOverrides(nameof(TestCommand.Save)));

		Assert.IsEmpty(service.GetBindings(TestCommand.Save));
		Assert.IsEmpty(service.GetBindings(TestCommand.None));
	}

	/// <summary>
	/// Pins that a command's stored order is the order of its override entry: the entry declares two bindings,
	/// and the lookup returns them exactly as declared.
	/// </summary>
	[TestMethod]
	public void GetBindings_OverrideWithTwoBindings_ReturnsTheEntryOrder()
	{
		KeyBindingService service = CreateService(
			CreateOverrides(nameof(TestCommand.Save), ("X", (int)KeyModifiers.Control), ("Q", (int)KeyModifiers.None))
		);

		IReadOnlyList<KeyChord> bindings = service.GetBindings(TestCommand.Save);

		Assert.HasCount(2, bindings);
		Assert.AreEqual(new KeyStroke(KeyCode.X, KeyModifiers.Control), bindings[0]);
		Assert.AreEqual(new KeyStroke(KeyCode.Q, KeyModifiers.None), bindings[1]);
	}

	[TestMethod]
	public void GetBindings_RepeatedReads_ReturnTheSameListWithoutCopyingIt()
	{
		KeyBindingService service = CreateService();

		IReadOnlyList<KeyChord> first = service.GetBindings(TestCommand.Find);

		Assert.AreSequenceEqual([new KeyStroke(KeyCode.F, KeyModifiers.Control), new KeyStroke(KeyCode.H, KeyModifiers.Control)], first);
		Assert.AreSame(first, service.GetBindings(TestCommand.Find));
		Assert.AreSame(service.GetBindings(TestCommand.Undo), service.GetBindings(TestCommand.Undo));
	}

	[TestMethod]
	public void GetBindings_ReturnsAListThatCannotBeChangedThroughItsInterfaces()
	{
		KeyBindingService service = CreateService();

		var bindings = (IList<KeyChord>)service.GetBindings(TestCommand.Find);

		Assert.IsTrue(bindings.IsReadOnly);
		Assert.ThrowsExactly<NotSupportedException>(() => bindings.Add(new KeyStroke(KeyCode.Q, KeyModifiers.None)));
		Assert.ThrowsExactly<NotSupportedException>(() => bindings[0] = new KeyStroke(KeyCode.Q, KeyModifiers.None));
	}

	[TestMethod]
	public async Task GetBindings_AfterAnApply_ReturnsTheNewBindingsAndLeavesAnEarlierListUnchanged()
	{
		KeyBindingService service = CreateService();
		IReadOnlyList<KeyChord> before = service.GetBindings(TestCommand.Save);

		var replacement = new KeyStroke(KeyCode.X, KeyModifiers.Control);

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ApplyAsync(TestCommand.Save, [replacement]));

		IReadOnlyList<KeyChord> after = service.GetBindings(TestCommand.Save);

		Assert.AreSequenceEqual([new KeyStroke(KeyCode.S, KeyModifiers.Control)], before);
		Assert.AreSequenceEqual([replacement], after);
		Assert.AreSame(after, service.GetBindings(TestCommand.Save));

		// A command the change did not touch keeps answering with its own list.
		Assert.AreSequenceEqual([new KeyStroke(KeyCode.Z, KeyModifiers.Control)], service.GetBindings(TestCommand.Undo));
	}

	[TestMethod]
	public async Task GetShortcutText_FormatterStateReachesEveryCommandAtTheNextCommitOnly()
	{
		var formatter = new SuffixFormatter();
		KeyBindingService service = CreateService(displayTextFormatter: formatter);

		Assert.AreEqual("Control+Z", service.GetShortcutText(TestCommand.Undo));

		// A read never runs the formatter again.
		formatter.Suffix = "!";

		Assert.AreEqual("Control+Z", service.GetShortcutText(TestCommand.Undo));

		// A commit that touches another command formats every command, so the formatter's outside state reaches them all.
		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ApplyAsync(TestCommand.Save, [new KeyStroke(KeyCode.X, KeyModifiers.Control)]));

		Assert.AreEqual("Control+Z!", service.GetShortcutText(TestCommand.Undo));
		Assert.AreEqual("Control+X!", service.GetShortcutText(TestCommand.Save));
	}

	[TestMethod]
	public void GetShortcutText_ReturnsExactTexts()
	{
		KeyBindingService service = CreateService(CreateOverrides(nameof(TestCommand.Save)));

		Assert.AreEqual("Control+Z", service.GetShortcutText(TestCommand.Undo));
		Assert.AreEqual("Control+F / Control+H", service.GetShortcutText(TestCommand.Find));
		Assert.AreEqual("Fallback", service.GetShortcutText(TestCommand.Save, "Fallback"));
		Assert.AreEqual("Fallback", service.GetShortcutText(TestCommand.None, "Fallback"));
		Assert.AreEqual(string.Empty, service.GetShortcutText(TestCommand.None));
	}

	[TestMethod]
	public void GetShortcutText_UsesConfiguredFormatter()
	{
		KeyBindingService service = CreateService(displayTextFormatter: new BracketFormatter());
		Assert.AreEqual("[F] / [H]", service.GetShortcutText(TestCommand.Find));
	}

	/// <summary>
	/// Pins that the precomputed shortcut text is rebuilt by every mutation: a text that only reflected
	/// the construction-time bindings would keep showing the old chord after an <c>Apply</c> and would not return
	/// to the default after a <c>Reset</c>.
	/// </summary>
	[TestMethod]
	public async Task GetShortcutText_AfterApplyAndReset_TracksTheCurrentBindings()
	{
		KeyBindingService service = CreateService();

		Assert.AreEqual("Control+S", service.GetShortcutText(TestCommand.Save));

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ApplyAsync(TestCommand.Save, [new KeyStroke(KeyCode.X, KeyModifiers.Control)]));
		Assert.AreEqual("Control+X", service.GetShortcutText(TestCommand.Save));

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ResetAsync(TestCommand.Save));
		Assert.AreEqual("Control+S", service.GetShortcutText(TestCommand.Save));
	}

	[TestMethod]
	public void TryGetCommandId_ByChord_ReturnsTheOwningCommand()
	{
		KeyBindingService service = CreateChordService();

		Assert.IsTrue(
			service.TryGetCommandId(
				new KeyChord(new KeyStroke(KeyCode.K, KeyModifiers.Control), new KeyStroke(KeyCode.S, KeyModifiers.Control)),
				null,
				out string? saveAll
			)
		);

		Assert.AreEqual(TestCommand.SaveAll, saveAll);

		// A single stroke is a one-stroke chord.
		Assert.IsTrue(service.TryGetCommandId(new KeyStroke(KeyCode.S, KeyModifiers.Control), null, out string? save));
		Assert.AreEqual(TestCommand.Save, save);

		// The prefix both chords share is bound to nothing.
		Assert.IsFalse(service.TryGetCommandId(new KeyStroke(KeyCode.K, KeyModifiers.Control), null, out _));
	}

	[TestMethod]
	public void IsChordPrefix_ReportsUnboundPrefixesOnly()
	{
		KeyBindingService service = CreateChordService();

		Assert.IsTrue(service.IsChordPrefix(new KeyStroke(KeyCode.K, KeyModifiers.Control), null, _ => true));

		Assert.IsFalse(
			service.IsChordPrefix(
				new KeyChord(new KeyStroke(KeyCode.K, KeyModifiers.Control), new KeyStroke(KeyCode.S, KeyModifiers.Control)),
				null,
				_ => true
			)
		);

		Assert.IsFalse(service.IsChordPrefix(new KeyStroke(KeyCode.S, KeyModifiers.Control), null, _ => true));
	}

	[TestMethod]
	public void IsChordPrefix_PredicateRejectsEveryCommandUnderThePrefix_ReportsFalse()
	{
		KeyBindingService service = CreateChordService();
		var asked = new List<string>();

		bool result = service.IsChordPrefix(
			new KeyStroke(KeyCode.K, KeyModifiers.Control),
			null,

			command =>
			{
				asked.Add(command);
				return false;
			}
		);

		// Both chords that start with Control+K belong to a command, and the predicate saw each command once.
		Assert.IsFalse(result);
		Assert.HasCount(2, asked);
		Assert.Contains(TestCommand.SaveAll, asked);
		Assert.Contains(TestCommand.Find, asked);
	}

	[TestMethod]
	public void IsChordPrefix_PredicateAcceptsOneCommandUnderThePrefix_ReportsTrue()
	{
		KeyBindingService service = CreateChordService();
		Assert.IsTrue(service.IsChordPrefix(new KeyStroke(KeyCode.K, KeyModifiers.Control), null, command => command == TestCommand.Find));
	}

	[TestMethod]
	public void IsChordPrefix_PredicateAcceptsACommand_StopsAskingAtThatCommand()
	{
		KeyBindingService service = CreateChordService();
		int calls = 0;

		bool result = service.IsChordPrefix(
			new KeyStroke(KeyCode.K, KeyModifiers.Control),
			null,

			_ =>
			{
				calls++;
				return true;
			}
		);

		Assert.IsTrue(result);
		Assert.AreEqual(1, calls);
	}

	[TestMethod]
	public void IsChordPrefix_CommandWithSeveralChordsUnderOnePrefix_IsOfferedToThePredicateOnce()
	{
		var catalog = new KeyBindingCatalog([
			new KeyBindingDescriptor(
				TestCommand.SaveAll,
				KeyBindingRemappingPolicy.Remappable,
				new KeyChord(new KeyStroke(KeyCode.K, KeyModifiers.Control), new KeyStroke(KeyCode.S, KeyModifiers.Control)),
				new KeyChord(new KeyStroke(KeyCode.K, KeyModifiers.Control), new KeyStroke(KeyCode.A, KeyModifiers.Control))
			),
		]);

		KeyBindingService service = CreateService(catalog: catalog);
		var asked = new List<string>();

		service.IsChordPrefix(
			new KeyStroke(KeyCode.K, KeyModifiers.Control),
			null,

			command =>
			{
				asked.Add(command);
				return false;
			}
		);

		Assert.HasCount(1, asked);
	}

	[TestMethod]
	public void IsChordPrefix_PredicateSeesOnlyTheCommandsOfTheContextAndTheAlwaysActiveOnes()
	{
		KeyBindingService service = CreateModeChordService();
		var asked = new List<string>();

		bool result = service.IsChordPrefix(
			new KeyStroke(KeyCode.K, KeyModifiers.Control),
			TextureContext,

			command =>
			{
				asked.Add(command);
				return false;
			}
		);

		// The chord is bound to SaveAll in the geometry context and to Find in the texture context.
		Assert.IsFalse(result);
		Assert.HasCount(1, asked);
		Assert.AreEqual(TestCommand.Find, asked[0]);
	}

	[TestMethod]
	public void IsChordPrefix_NullPredicate_Throws()
	{
		KeyBindingService service = CreateChordService();
		Assert.ThrowsExactly<ArgumentNullException>(() => service.IsChordPrefix(new KeyStroke(KeyCode.K, KeyModifiers.Control), null, null!));
	}

	[TestMethod]
	public void GetBindings_ChordCatalog_ReturnsTheChord()
	{
		Assert.AreEqual(
			new KeyChord(new KeyStroke(KeyCode.K, KeyModifiers.Control), new KeyStroke(KeyCode.S, KeyModifiers.Control)),
			CreateChordService().GetBindings(TestCommand.SaveAll)[0]
		);
	}

	[TestMethod]
	public void GetShortcutText_RendersChordStrokesWithTheFormatter()
	{
		KeyBindingService service = CreateChordService();

		Assert.AreEqual("Control+K, Control+S", service.GetShortcutText(TestCommand.SaveAll));
		Assert.AreEqual("Control+K, Control+F", service.GetShortcutText(TestCommand.Find));
	}

	/// <summary>
	/// Pins the blank-token contract on a context-scoped catalog: an empty, whitespace-only, or otherwise undeclared
	/// token resolves only the always-active bindings and never a context-scoped one.
	/// </summary>
	[TestMethod]
	public void TryGetCommandId_BlankOrUndeclaredToken_ResolvesOnlyAlwaysActiveBindings()
	{
		KeyBindingService service = CreateContextService();
		var contextScoped = new KeyStroke(KeyCode.E, KeyModifiers.None);

		foreach (string? token in new[] { "", "   ", "Gemoetry" })
		{
			Assert.IsTrue(service.TryGetCommandId(new KeyStroke(KeyCode.S, KeyModifiers.Control), token, out string? alwaysCommand));
			Assert.AreEqual(TestCommand.Save, alwaysCommand, $"'{token}' must still resolve the always-active binding.");

			Assert.IsFalse(service.TryGetCommandId(contextScoped, token, out _), $"'{token}' must not resolve a context-scoped binding.");
		}
	}

	/// <summary>
	/// Pins that a blank or undeclared token reports only the always-active prefix relationships,
	/// never a context-scoped one: the catalog declares a chord prefix in each scope, and only the always-active
	/// one is reported for a token the catalog does not declare.
	/// </summary>
	[TestMethod]
	public void IsChordPrefix_BlankOrUndeclaredToken_ReportsOnlyAlwaysActivePrefixes()
	{
		var alwaysActivePrefix = new KeyStroke(KeyCode.K, KeyModifiers.Control);
		var contextScopedPrefix = new KeyStroke(KeyCode.J, KeyModifiers.Control);

		KeyBindingService service = CreateService(
			catalog: new KeyBindingCatalog([
				new KeyBindingDescriptor(
					TestCommand.SaveAll,
					KeyBindingRemappingPolicy.Remappable,
					new KeyChord(alwaysActivePrefix, new KeyStroke(KeyCode.S, KeyModifiers.Control))
				),

				new KeyBindingDescriptor(
					TestCommand.Find,
					KeyBindingRemappingPolicy.Remappable,
					new KeyChord(contextScopedPrefix, new KeyStroke(KeyCode.F, KeyModifiers.Control))
				)
				{
					Context = GeometryContext,
				},
			])
		);

		foreach (string? token in new[] { "", "   ", "Gemoetry" })
		{
			Assert.IsTrue(service.IsChordPrefix(alwaysActivePrefix, token, _ => true), $"'{token}' must report the always-active prefix.");
			Assert.IsFalse(service.IsChordPrefix(contextScopedPrefix, token, _ => true), $"'{token}' must not report a context-scoped prefix.");
		}
	}

	[TestMethod]
	public void GetShortcutText_EveryBindingShadowed_ReturnsFallback()
	{
		// Save's override claims both of Find's defaults, so Find has no dispatching binding left.
		KeyBindingService service = CreateService(
			CreateOverrides(nameof(TestCommand.Save), ("F", (int)KeyModifiers.Control), ("H", (int)KeyModifiers.Control))
		);

		Assert.IsEmpty(service.GetBindings(TestCommand.Find));
		Assert.AreEqual("Fallback", service.GetShortcutText(TestCommand.Find, "Fallback"));
	}
}
