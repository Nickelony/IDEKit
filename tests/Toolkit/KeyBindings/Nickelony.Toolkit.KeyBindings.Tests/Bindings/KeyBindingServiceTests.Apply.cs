using Nickelony.Toolkit.KeyBindings.OverrideEntries;
using Nickelony.Toolkit.KeyBindings.Testing;
using static Nickelony.Toolkit.KeyBindings.Testing.KeyBindingTestHelpers;

namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Covers the mutation surface: apply, the conflict policies, persistence failures, and the change notification.
/// </summary>
public partial class KeyBindingServiceTests
{
	[TestMethod]
	public async Task Apply_FreeStroke_StoresOverridePersistsAndRebinds()
	{
		var overrides = new KeyBindingOverrides();

		KeyBindingOverrides? saved = null;

		int saveCount = 0;
		int fired = 0;

		KeyBindingService service = CreateService(
			overrides,

			snapshot =>
			{
				saveCount++;
				saved = snapshot;

				return true;
			}
		);

		service.BindingsChanged += (_, _) => fired++;

		KeyBindingOutcome outcome = await service.ApplyAsync(TestCommand.Save, [new KeyStroke(KeyCode.X, KeyModifiers.Control)]);

		Assert.AreEqual(KeyBindingOutcome.Succeeded, outcome);

		// A successful mutation persists exactly one snapshot, so the document never trails the runtime
		// state.
		Assert.AreEqual(1, saveCount);
		Assert.AreEqual(1, fired);
		Assert.AreEqual(new KeyStroke(KeyCode.X, KeyModifiers.Control), service.GetBindings(TestCommand.Save)[0]);
		Assert.IsFalse(service.TryGetCommandId(new KeyStroke(KeyCode.S, KeyModifiers.Control), null, out _));
		Assert.IsNotNull(saved);
		Assert.AreEqual(KeyBindingOverrides.CurrentVersion, saved.Version);
		Assert.HasCount(1, saved.Entries);
		Assert.AreEqual(nameof(TestCommand.Save), saved.Entries[0].CommandId);
		Assert.AreEqual("X", saved.Entries[0].Bindings[0].Strokes[0].KeyName);
		Assert.AreEqual("Control", saved.Entries[0].Bindings[0].Strokes[0].Modifiers);

		// The store document is owned by the host and is never mutated by the service.
		Assert.HasCount(0, overrides.Entries);
	}

	[TestMethod]
	public async Task Apply_PersistenceFailure_ReturnsPersistenceFailedAndKeepsState()
	{
		var overrides = new KeyBindingOverrides();

		int fired = 0;
		KeyBindingService service = CreateService(overrides, _ => false);

		service.BindingsChanged += (_, _) => fired++;

		KeyBindingOutcome outcome = await service.ApplyAsync(TestCommand.Save, [new KeyStroke(KeyCode.X, KeyModifiers.Control)]);

		Assert.AreEqual(KeyBindingOutcome.PersistenceFailed, outcome);
		Assert.AreEqual(0, fired);
		Assert.AreEqual(new KeyStroke(KeyCode.S, KeyModifiers.Control), service.GetBindings(TestCommand.Save)[0]);
		Assert.IsEmpty(overrides.Entries);
	}

	/// <summary>
	/// Pins the documented throw channel of the mutation APIs: an exception from the overrides store
	/// is the host's to handle, and the runtime state is left untouched.
	/// </summary>
	[TestMethod]
	public async Task Apply_StoreThrows_PropagatesAndKeepsState()
	{
		int fired = 0;
		KeyBindingService service = CreateService(null, _ => throw new InvalidOperationException("The store failed."));

		service.BindingsChanged += (_, _) => fired++;

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
			service.ApplyAsync(TestCommand.Save, [new KeyStroke(KeyCode.X, KeyModifiers.Control)])
		);

		Assert.AreEqual(0, fired);
		Assert.IsTrue(service.TryGetCommandId(new KeyStroke(KeyCode.S, KeyModifiers.Control), null, out string? command));
		Assert.AreEqual(TestCommand.Save, command);
	}

	/// <summary>
	/// Pins the documented save-then-throw divergence window: the service persists before it publishes, so a store
	/// that writes the snapshot and then throws leaves the document ahead of the runtime state instead of rolling
	/// either of them back.
	/// </summary>
	[TestMethod]
	public async Task Apply_StorePersistsThenThrows_LeavesTheDocumentAheadOfTheRuntimeState()
	{
		KeyBindingOverrides? persisted = null;

		KeyBindingService service = CreateService(
			null,

			snapshot =>
			{
				persisted = snapshot;
				throw new InvalidOperationException("The store failed after writing.");
			}
		);

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
			service.ApplyAsync(TestCommand.Save, [new KeyStroke(KeyCode.X, KeyModifiers.Control)])
		);

		Assert.IsNotNull(persisted);
		Assert.AreEqual("X", persisted.Entries[0].Bindings[0].Strokes[0].KeyName);
		Assert.AreEqual(new KeyStroke(KeyCode.S, KeyModifiers.Control), service.GetBindings(TestCommand.Save)[0]);
	}

	[TestMethod]
	public async Task Apply_IsolatedFromSavedSnapshot()
	{
		KeyBindingOverrides? saved = null;

		KeyBindingService service = CreateService(
			null,

			snapshot =>
			{
				saved = snapshot;
				return true;
			}
		);

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ApplyAsync(TestCommand.Save, [new KeyStroke(KeyCode.X, KeyModifiers.Control)]));

		Assert.IsNotNull(saved);
		saved.Entries[0].Bindings.Clear();
		saved.Entries[0].Bindings.Add(SingleStroke("Q", KeyModifiers.None));

		Assert.AreEqual(new KeyStroke(KeyCode.X, KeyModifiers.Control), service.GetBindings(TestCommand.Save)[0]);
	}

	/// <summary>
	/// Pins the commit ordering: the display text formatter runs before anything is committed, so a formatter
	/// that throws cannot leave the document, the applied overrides, and the published maps disagreeing.
	/// </summary>
	[TestMethod]
	public async Task Apply_ThrowingFormatter_DoesNotPersistOrPublish()
	{
		int fired = 0;
		int saveCount = 0;

		KeyBindingService service = CreateService(
			null,

			snapshot =>
			{
				saveCount++;
				return true;
			},

			displayTextFormatter: new ThrowingFormatter(KeyCode.X)
		);

		service.BindingsChanged += (_, _) => fired++;

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
			service.ApplyAsync(TestCommand.Save, [new KeyStroke(KeyCode.X, KeyModifiers.Control)])
		);

		Assert.AreEqual(0, saveCount);
		Assert.AreEqual(0, fired);
		Assert.AreEqual(new KeyStroke(KeyCode.S, KeyModifiers.Control), service.GetBindings(TestCommand.Save)[0]);

		// A later mutation works normally, so the failed apply left no half-applied state behind.
		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ApplyAsync(TestCommand.Save, [new KeyStroke(KeyCode.W, KeyModifiers.Control)]));
		Assert.AreEqual(1, saveCount);
		Assert.AreEqual(1, fired);
		Assert.AreEqual(new KeyStroke(KeyCode.W, KeyModifiers.Control), service.GetBindings(TestCommand.Save)[0]);
	}

	/// <summary>
	/// Pins that the overrides store receives its own copy of the candidate: a store that mutates the snapshot
	/// it is handed during <c>Save</c> cannot reach the state the service applies.
	/// </summary>
	[TestMethod]
	public async Task Apply_StoreMutatesTheSnapshotDuringSave_DoesNotAffectTheService()
	{
		KeyBindingService service = CreateService(
			null,

			snapshot =>
			{
				snapshot.Entries.Clear();
				return true;
			}
		);

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ApplyAsync(TestCommand.Save, [new KeyStroke(KeyCode.X, KeyModifiers.Control)]));
		Assert.AreEqual(new KeyStroke(KeyCode.X, KeyModifiers.Control), service.GetBindings(TestCommand.Save)[0]);

		// The applied override state must be the candidate too: a state the store had cleared would make
		// the reset a no-op and leave the applied chord bound.
		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ResetAsync(TestCommand.Save));
		Assert.AreEqual(new KeyStroke(KeyCode.S, KeyModifiers.Control), service.GetBindings(TestCommand.Save)[0]);
	}

	[TestMethod]
	public async Task Apply_EmptySet_StoresExplicitUnbind()
	{
		KeyBindingOverrides? saved = null;

		KeyBindingService service = CreateService(
			null,

			snapshot =>
			{
				saved = snapshot;
				return true;
			}
		);

		KeyBindingOutcome outcome = await service.ApplyAsync(TestCommand.Save, []);

		Assert.AreEqual(KeyBindingOutcome.Succeeded, outcome);
		Assert.IsEmpty(service.GetBindings(TestCommand.Save));
		Assert.IsFalse(service.TryGetCommandId(new KeyStroke(KeyCode.S, KeyModifiers.Control), null, out _));
		Assert.IsNotNull(saved);
		Assert.HasCount(1, saved.Entries);
		Assert.IsEmpty(saved.Entries[0].Bindings);
	}

	[TestMethod]
	public async Task Apply_ReplaceConflict_ShadowsOwnerDefaultWithoutRewritingIt()
	{
		KeyBindingOverrides? saved = null;

		KeyBindingService service = CreateReplacementService(saveOverrides: snapshot =>
		{
			saved = snapshot;
			return true;
		});

		KeyBindingOutcome outcome = await service.ApplyAsync(
			TestCommand.Save,
			[new KeyStroke(KeyCode.Z, KeyModifiers.Control)],
			KeyBindingConflictPolicy.Replace
		);

		Assert.AreEqual(KeyBindingOutcome.Succeeded, outcome);
		Assert.IsTrue(service.TryGetCommandId(new KeyStroke(KeyCode.Z, KeyModifiers.Control), null, out string? ownerCommand));
		Assert.AreEqual(TestCommand.Save, ownerCommand);
		Assert.AreEqual(new KeyStroke(KeyCode.U, KeyModifiers.Control), service.GetBindings(TestCommand.Undo)[0]);

		// Only the target command is persisted; the owner's catalog default is shadowed, not rewritten.
		Assert.IsNotNull(saved);
		Assert.HasCount(1, saved.Entries);
		Assert.AreEqual(nameof(TestCommand.Save), saved.Entries[0].CommandId);
	}

	[TestMethod]
	public async Task Apply_ReplaceConflict_ReportsTheChangeAsReachingOtherCommands()
	{
		KeyBindingService service = CreateReplacementService();
		BindingsChangedEventArgs? last = null;

		service.BindingsChanged += (_, args) => last = args;

		Assert.AreEqual(
			KeyBindingOutcome.Succeeded,
			await service.ApplyAsync(TestCommand.Save, [new KeyStroke(KeyCode.Z, KeyModifiers.Control)], KeyBindingConflictPolicy.Replace)
		);

		// The owner of the taken chord changed too, so the event cannot name only the applied command.
		Assert.IsNotNull(last);
		Assert.IsTrue(last.AffectsAllCommands);
		Assert.IsNull(last.CommandId);
	}

	[TestMethod]
	public async Task Apply_ReplaceWithoutConflict_StillNamesOnlyTheAppliedCommand()
	{
		KeyBindingService service = CreateReplacementService();
		BindingsChangedEventArgs? last = null;

		service.BindingsChanged += (_, args) => last = args;

		Assert.AreEqual(
			KeyBindingOutcome.Succeeded,
			await service.ApplyAsync(TestCommand.Save, [new KeyStroke(KeyCode.F5, KeyModifiers.None)], KeyBindingConflictPolicy.Replace)
		);

		Assert.IsNotNull(last);
		Assert.IsFalse(last.AffectsAllCommands);
		Assert.AreEqual(TestCommand.Save, last.CommandId);
	}

	[TestMethod]
	public async Task Apply_RejectNarrowingAnOverrideThatShadowedADefault_ReportsTheChangeAsReachingOtherCommands()
	{
		KeyBindingService service = CreateService(CreateOverrides(nameof(TestCommand.Save), ("Z", (int)KeyModifiers.Control)));
		BindingsChangedEventArgs? last = null;

		service.BindingsChanged += (_, args) => last = args;

		Assert.IsEmpty(service.GetBindings(TestCommand.Undo));
		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ApplyAsync(TestCommand.Save, [new KeyStroke(KeyCode.F5, KeyModifiers.None)]));

		// Save gave up Ctrl+Z, so Undo regains its default and the event cannot name only Save.
		Assert.AreEqual(new KeyStroke(KeyCode.Z, KeyModifiers.Control), service.GetBindings(TestCommand.Undo)[0]);
		Assert.IsNotNull(last);
		Assert.IsTrue(last.AffectsAllCommands);
		Assert.IsNull(last.CommandId);
	}

	[TestMethod]
	public async Task Apply_RejectWithAnUnrelatedOverrideInPlace_NamesOnlyTheAppliedCommand()
	{
		KeyBindingOverrides overrides = CreateOverrides(nameof(TestCommand.Save), ("X", (int)KeyModifiers.Control));

		overrides.Entries.Add(CreateOverrides(nameof(TestCommand.Undo), ("U", (int)KeyModifiers.Control)).Entries[0]);

		KeyBindingService service = CreateService(overrides);
		BindingsChangedEventArgs? last = null;

		service.BindingsChanged += (_, args) => last = args;

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ApplyAsync(TestCommand.Save, [new KeyStroke(KeyCode.F5, KeyModifiers.None)]));

		Assert.IsNotNull(last);
		Assert.IsFalse(last.AffectsAllCommands);
		Assert.AreEqual(TestCommand.Save, last.CommandId);
	}

	[TestMethod]
	public async Task Apply_ReplaceConflict_WithOverrideBackedOwner_RewritesOwnerEntry()
	{
		KeyBindingOverrides overrides = CreateOverrides(nameof(TestCommand.Undo), ("Z", (int)KeyModifiers.Control), ("U", (int)KeyModifiers.Control));

		KeyBindingOverrides? saved = null;

		KeyBindingService service = CreateReplacementService(
			overrides,

			snapshot =>
			{
				saved = snapshot;
				return true;
			}
		);

		KeyBindingOutcome outcome = await service.ApplyAsync(
			TestCommand.Save,
			[new KeyStroke(KeyCode.Z, KeyModifiers.Control)],
			KeyBindingConflictPolicy.Replace
		);

		Assert.AreEqual(KeyBindingOutcome.Succeeded, outcome);
		Assert.IsNotNull(saved);
		Assert.HasCount(2, saved.Entries);

		KeyBindingOverrideEntry undoEntry = saved.Entries.Single(entry => entry.CommandId == nameof(TestCommand.Undo));
		Assert.AreEqual("U", undoEntry.Bindings[0].Strokes[0].KeyName);
	}

	[TestMethod]
	public async Task Apply_ReplaceConflict_KeepsTheOwnersUnparsedStrokeInThePersistedEntry()
	{
		KeyBindingOverrides overrides = CreateOverrides(
			nameof(TestCommand.Undo),
			("Z", (int)KeyModifiers.Control),
			("NotAKey", 0),
			("U", (int)KeyModifiers.Control)
		);

		KeyBindingOverrides? saved = null;

		KeyBindingService service = CreateReplacementService(
			overrides,

			snapshot =>
			{
				saved = snapshot;
				return true;
			}
		);

		Assert.AreEqual(
			KeyBindingOutcome.Succeeded,
			await service.ApplyAsync(TestCommand.Save, [new KeyStroke(KeyCode.Z, KeyModifiers.Control)], KeyBindingConflictPolicy.Replace)
		);

		Assert.IsNotNull(saved);

		KeyBindingOverrideEntry undoEntry = saved.Entries.Single(entry => entry.CommandId == nameof(TestCommand.Undo));

		Assert.AreSequenceEqual(["NotAKey", "U"], [.. undoEntry.Bindings.Select(binding => binding.Strokes[0].KeyName)]);
	}

	[TestMethod]
	public async Task Apply_ReplaceConflict_WithSingleOwnerBinding_RemovesOwnerEntry()
	{
		KeyBindingOverrides overrides = CreateOverrides(nameof(TestCommand.Undo), ("Z", (int)KeyModifiers.Control));
		KeyBindingOverrides? saved = null;

		KeyBindingService service = CreateReplacementService(
			overrides,

			snapshot =>
			{
				saved = snapshot;
				return true;
			}
		);

		KeyBindingOutcome outcome = await service.ApplyAsync(
			TestCommand.Save,
			[new KeyStroke(KeyCode.Z, KeyModifiers.Control)],
			KeyBindingConflictPolicy.Replace
		);

		Assert.AreEqual(KeyBindingOutcome.Succeeded, outcome);
		Assert.IsNotNull(saved);
		Assert.HasCount(1, saved.Entries);
		Assert.AreEqual(nameof(TestCommand.Save), saved.Entries[0].CommandId);

		// The owner falls back to its catalog defaults, whose conflicting stroke stays shadowed.
		Assert.AreEqual(new KeyStroke(KeyCode.U, KeyModifiers.Control), service.GetBindings(TestCommand.Undo)[0]);
	}

	[TestMethod]
	public async Task Apply_ReplaceConflict_WithMultipleOwners_RewritesEveryOwner()
	{
		KeyBindingOverrides overrides = CreateOverrides(nameof(TestCommand.Undo), ("Z", (int)KeyModifiers.Control));

		overrides.Entries.Add(
			new KeyBindingOverrideEntry { CommandId = nameof(TestCommand.Redo), Bindings = [SingleStroke("Y", KeyModifiers.Control)] }
		);

		KeyBindingService service = CreateReplacementService(overrides);

		KeyBindingOutcome outcome = await service.ApplyAsync(
			TestCommand.Save,
			[new KeyStroke(KeyCode.Z, KeyModifiers.Control), new KeyStroke(KeyCode.Y, KeyModifiers.Control)],
			KeyBindingConflictPolicy.Replace
		);

		Assert.AreEqual(KeyBindingOutcome.Succeeded, outcome);
		Assert.IsTrue(service.TryGetCommandId(new KeyStroke(KeyCode.Z, KeyModifiers.Control), null, out string? ownerCommand));
		Assert.AreEqual(TestCommand.Save, ownerCommand);
		Assert.IsTrue(service.TryGetCommandId(new KeyStroke(KeyCode.Y, KeyModifiers.Control), null, out ownerCommand));
		Assert.AreEqual(TestCommand.Save, ownerCommand);

		// Both owners fall back to their catalog defaults; only the shadowed strokes are omitted.
		Assert.AreEqual(new KeyStroke(KeyCode.U, KeyModifiers.Control), service.GetBindings(TestCommand.Undo)[0]);
		Assert.IsEmpty(service.GetBindings(TestCommand.Redo));
	}

	[TestMethod]
	public async Task Apply_ReplaceConflict_WithHostManagedOwner_ReturnsConflict()
	{
		KeyBindingService service = CreateService();

		KeyBindingOutcome outcome = await service.ApplyAsync(
			TestCommand.Save,
			[new KeyStroke(KeyCode.Y, KeyModifiers.Control)],
			KeyBindingConflictPolicy.Replace
		);

		Assert.AreEqual(KeyBindingOutcome.Conflict, outcome);
		Assert.AreEqual(new KeyStroke(KeyCode.Y, KeyModifiers.Control), service.GetBindings(TestCommand.Redo)[0]);
	}

	[TestMethod]
	public async Task Apply_ReplaceConflict_WithHostReservedOwner_ReturnsConflict()
	{
		KeyBindingService service = CreateService();

		KeyBindingOutcome outcome = await service.ApplyAsync(
			TestCommand.Save,
			[new KeyStroke(KeyCode.F4, KeyModifiers.Alt)],
			KeyBindingConflictPolicy.Replace
		);

		Assert.AreEqual(KeyBindingOutcome.Conflict, outcome);
		Assert.AreEqual(new KeyStroke(KeyCode.F4, KeyModifiers.Alt), service.GetBindings(TestCommand.Exit)[0]);
	}

	[TestMethod]
	public async Task Apply_DefaultConflictPolicy_RejectsConflicts()
	{
		KeyBindingOverrides? saved = null;

		KeyBindingService service = CreateService(
			null,

			snapshot =>
			{
				saved = snapshot;
				return true;
			}
		);

		KeyBindingOutcome outcome = await service.ApplyAsync(TestCommand.Save, [new KeyStroke(KeyCode.Z, KeyModifiers.Control)]);

		Assert.AreEqual(KeyBindingOutcome.Conflict, outcome);
		Assert.IsNull(saved);
		Assert.AreEqual(new KeyStroke(KeyCode.S, KeyModifiers.Control), service.GetBindings(TestCommand.Save)[0]);
	}

	[TestMethod]
	public async Task Apply_PolicyOutcomes_AreReportedPerCommand()
	{
		KeyBindingService service = CreateService();

		Assert.AreEqual(KeyBindingOutcome.HostReservedCommand, await service.ApplyAsync(TestCommand.Exit, [new KeyStroke(KeyCode.F5, KeyModifiers.None)]));
		Assert.AreEqual(KeyBindingOutcome.HostManagedCommand, await service.ApplyAsync(TestCommand.Redo, [new KeyStroke(KeyCode.F5, KeyModifiers.None)]));
		Assert.AreEqual(KeyBindingOutcome.UnknownCommand, await service.ApplyAsync(TestCommand.None, [new KeyStroke(KeyCode.F5, KeyModifiers.None)]));

		Assert.AreEqual(
			KeyBindingOutcome.DuplicateInCommand,
			await service.ApplyAsync(TestCommand.Save, [new KeyStroke(KeyCode.F5, KeyModifiers.None), new KeyStroke(KeyCode.F5, KeyModifiers.None)])
		);
	}

	[TestMethod]
	public async Task Apply_UninitializedStroke_Throws() =>
		await Assert.ThrowsExactlyAsync<ArgumentException>(() => CreateService().ApplyAsync(TestCommand.Save, [default]));

	[TestMethod]
	public async Task Apply_UndefinedConflictPolicy_Throws()
	{
		await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
			CreateService().ApplyAsync(TestCommand.Save, [new KeyStroke(KeyCode.F5, KeyModifiers.None)], (KeyBindingConflictPolicy)7)
		);
	}

	[TestMethod]
	public async Task Apply_AfterFailedReplace_StillPublishesLaterChanges()
	{
		KeyBindingOverrides? persisted = null;

		KeyBindingService service = CreateService(
			null,

			snapshot =>
			{
				persisted = snapshot;
				return true;
			}
		);

		Assert.AreEqual(
			KeyBindingOutcome.Conflict,
			await service.ApplyAsync(TestCommand.Save, [new KeyStroke(KeyCode.Y, KeyModifiers.Control)], KeyBindingConflictPolicy.Replace)
		);

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ApplyAsync(TestCommand.Save, [new KeyStroke(KeyCode.X, KeyModifiers.Control)]));

		Assert.AreEqual(new KeyStroke(KeyCode.X, KeyModifiers.Control), service.GetBindings(TestCommand.Save)[0]);
		Assert.IsTrue(service.TryGetCommandId(new KeyStroke(KeyCode.X, KeyModifiers.Control), null, out string? ownerCommand));
		Assert.AreEqual(TestCommand.Save, ownerCommand);
		Assert.IsNotNull(persisted);
	}

	[TestMethod]
	public async Task Apply_StrokeClaimedByAPreservedEntry_IsRejectedForBothPolicies()
	{
		KeyBindingOverrides overrides = CreateOverrides(nameof(TestCommand.None), ("X", (int)KeyModifiers.Control));
		KeyBindingOverrides? saved = null;
		int fired = 0;

		KeyBindingService service = CreateService(
			overrides,

			snapshot =>
			{
				saved = snapshot;
				return true;
			}
		);

		service.BindingsChanged += (_, _) => fired++;

		Assert.AreEqual(KeyBindingOutcome.Conflict, await service.ApplyAsync(TestCommand.Save, [new KeyStroke(KeyCode.X, KeyModifiers.Control)]));

		Assert.AreEqual(
			KeyBindingOutcome.Conflict,
			await service.ApplyAsync(TestCommand.Save, [new KeyStroke(KeyCode.X, KeyModifiers.Control)], KeyBindingConflictPolicy.Replace)
		);

		// The rejected proposal is never persisted, so a preserved entry can never share a stroke with a
		// cataloged override - the document that would fail to load on a later run is never written.
		Assert.IsNull(saved);
		Assert.AreEqual(0, fired);
		Assert.AreEqual(new KeyStroke(KeyCode.S, KeyModifiers.Control), service.GetBindings(TestCommand.Save)[0]);
	}

	[TestMethod]
	public async Task Apply_FreeStrokeWithAPreservedEntryPresent_Succeeds()
	{
		KeyBindingOverrides overrides = CreateOverrides(nameof(TestCommand.None), ("X", (int)KeyModifiers.Control));
		KeyBindingService service = CreateService(overrides);

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ApplyAsync(TestCommand.Save, [new KeyStroke(KeyCode.F5, KeyModifiers.None)]));
	}

	[TestMethod]
	public async Task Apply_ChordThatExtendsTheCommandsOwnPreviousOverride_Succeeds()
	{
		KeyBindingService service = CreateService();

		var controlQ = new KeyStroke(KeyCode.Q, KeyModifiers.Control);
		var extended = new KeyChord(controlQ, new KeyStroke(KeyCode.W, KeyModifiers.Control));

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ApplyAsync(TestCommand.Save, [controlQ]));

		// The second override replaces the first, so the first is not an entry that the cataloged command's next chord can collide with.
		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ApplyAsync(TestCommand.Save, [extended]));
		Assert.AreEqual(extended, service.GetBindings(TestCommand.Save)[0]);
	}

	[TestMethod]
	public async Task BindingsChanged_FiresOncePerMutationAndNotForReads()
	{
		KeyBindingService service = CreateService();
		int fired = 0;
		BindingsChangedEventArgs? last = null;

		service.BindingsChanged += (_, args) =>
		{
			fired++;
			last = args;
		};

		service.GetBindings(TestCommand.Save);
		service.GetShortcutText(TestCommand.Save);
		service.Validate(TestCommand.Save, [new KeyStroke(KeyCode.F5, KeyModifiers.None)]);
		Assert.AreEqual(0, fired);

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ApplyAsync(TestCommand.Save, [new KeyStroke(KeyCode.X, KeyModifiers.Control)]));
		Assert.AreEqual(1, fired);

		// The payload names the mutated command and marks the change as per-command, so a host refreshes
		// only that command's presentation.
		Assert.AreEqual(TestCommand.Save, last!.CommandId);
		Assert.IsFalse(last.AffectsAllCommands);

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ResetAsync(TestCommand.Save));
		Assert.AreEqual(2, fired);
		Assert.AreEqual(TestCommand.Save, last!.CommandId);

		// Re-add an override so the next ResetAll has state to clear and actually notifies.
		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ApplyAsync(TestCommand.Save, [new KeyStroke(KeyCode.X, KeyModifiers.Control)]));
		Assert.AreEqual(3, fired);

		// A ResetAll that clears overrides reports the change through AffectsAllCommands; the command value is the
		// identity's default (TestCommand.None here) and is not meant to be read.
		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ResetAllAsync());
		Assert.AreEqual(4, fired);
		Assert.IsTrue(last!.AffectsAllCommands);
		Assert.IsNull(last.CommandId);

		// A ResetAll with nothing left to clear reports success without a notification.
		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ResetAllAsync());
		Assert.AreEqual(4, fired);
	}

	/// <summary>
	/// Pins the documented handler-exception channel: a throwing handler does not roll the mutation back -
	/// the state is committed before the event is raised - and the exception propagates to the operation
	/// that raised it.
	/// </summary>
	[TestMethod]
	public async Task BindingsChanged_HandlerThrows_StateStaysCommittedAndTheExceptionPropagates()
	{
		KeyBindingOverrides? saved = null;

		KeyBindingService service = CreateService(
			null,

			snapshot =>
			{
				saved = snapshot;
				return true;
			}
		);

		service.BindingsChanged += (_, _) => throw new InvalidOperationException("The handler failed.");

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
			service.ApplyAsync(TestCommand.Save, [new KeyStroke(KeyCode.X, KeyModifiers.Control)])
		);

		// The rebinding is live and persisted even though the handler threw.
		Assert.IsNotNull(saved);
		Assert.AreEqual("X", saved.Entries[0].Bindings[0].Strokes[0].KeyName);
		Assert.IsTrue(service.TryGetCommandId(new KeyStroke(KeyCode.X, KeyModifiers.Control), null, out string? command));
		Assert.AreEqual(TestCommand.Save, command);
		Assert.IsFalse(service.TryGetCommandId(new KeyStroke(KeyCode.S, KeyModifiers.Control), null, out _));
	}

	[TestMethod]
	public async Task BindingsChanged_AHandlerThatStartsAnotherMutation_FindsItQueuedBehindTheTurnOfTheFirst()
	{
		KeyBindingService service = CreateService(null, _ => true);

		Task<KeyBindingOutcome>? second = null;
		bool? secondFinishedInsideTheHandler = null;
		int raised = 0;

		service.BindingsChanged += (_, _) =>
		{
			if (Interlocked.Increment(ref raised) != 1)
				return;

			second = service.ResetAsync(TestCommand.Save);
			secondFinishedInsideTheHandler = second.Wait(TimeSpan.FromMilliseconds(200));
		};

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ApplyAsync(TestCommand.Save, [new KeyStroke(KeyCode.X, KeyModifiers.Control)]));

		Assert.IsFalse(secondFinishedInsideTheHandler, "The turn of the first mutation is held while its handlers run.");
		Assert.IsNotNull(second);
		Assert.AreEqual(KeyBindingOutcome.Succeeded, await second);
	}

	[TestMethod]
	public async Task Apply_PrefixConflict_IsRejectedForBothPoliciesAndNeverPersisted()
	{
		KeyBindingOverrides? saved = null;

		KeyBindingService service = CreateChordService(saveOverrides: snapshot =>
		{
			saved = snapshot;
			return true;
		});

		KeyChord prefix = new(new KeyStroke(KeyCode.K, KeyModifiers.Control));

		Assert.AreEqual(KeyBindingOutcome.PrefixConflict, await service.ApplyAsync(TestCommand.Build, [prefix]));
		Assert.AreEqual(KeyBindingOutcome.PrefixConflict, await service.ApplyAsync(TestCommand.Build, [prefix], KeyBindingConflictPolicy.Replace));

		Assert.IsNull(saved);
		Assert.AreEqual(new KeyStroke(KeyCode.F9, KeyModifiers.None), service.GetBindings(TestCommand.Build)[0]);
	}

	[TestMethod]
	public async Task Apply_ChordForAnUnboundPrefix_SucceedsAndBinds()
	{
		KeyBindingService service = CreateChordService();
		var chord = new KeyChord(new KeyStroke(KeyCode.K, KeyModifiers.Control), new KeyStroke(KeyCode.Z, KeyModifiers.Control));

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ApplyAsync(TestCommand.Undo, [chord]));

		Assert.IsTrue(service.TryGetCommandId(chord, null, out string? undo));
		Assert.AreEqual(TestCommand.Undo, undo);
		Assert.IsTrue(service.IsChordPrefix(new KeyStroke(KeyCode.K, KeyModifiers.Control), null, _ => true));
	}

	[TestMethod]
	public async Task Apply_ChordReplacingItsOwnDefault_RemovesThePlainBinding()
	{
		KeyBindingService service = CreateChordService();

		Assert.AreEqual(
			KeyBindingOutcome.Succeeded,

			await service.ApplyAsync(
				TestCommand.Build,
				[new KeyChord(new KeyStroke(KeyCode.F9, KeyModifiers.None), new KeyStroke(KeyCode.F10, KeyModifiers.None))]
			)
		);

		// The command's own old default disappears with the proposal, so no prefix conflict is raised and
		// the old stroke is only a prefix now.
		Assert.IsFalse(service.TryGetCommandId(new KeyStroke(KeyCode.F9, KeyModifiers.None), null, out _));
		Assert.IsTrue(service.IsChordPrefix(new KeyStroke(KeyCode.F9, KeyModifiers.None), null, _ => true));
	}

	[TestMethod]
	public async Task Apply_ChordOverride_RoundTripsThroughTheSnapshot()
	{
		KeyBindingOverrides? saved = null;

		KeyBindingService service = CreateChordService(saveOverrides: snapshot =>
		{
			saved = snapshot;
			return true;
		});

		var chord = new KeyChord(
			new KeyStroke(KeyCode.K, KeyModifiers.Control),
			new KeyStroke(KeyCode.Z, KeyModifiers.Control),
			new KeyStroke(KeyCode.F9, KeyModifiers.None)
		);

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ApplyAsync(TestCommand.Undo, [chord]));

		Assert.IsNotNull(saved);
		Assert.HasCount(1, saved.Entries);
		Assert.HasCount(1, saved.Entries[0].Bindings);
		Assert.HasCount(3, saved.Entries[0].Bindings[0].Strokes);
		Assert.AreEqual("K", saved.Entries[0].Bindings[0].Strokes[0].KeyName);
		Assert.AreEqual("Control", saved.Entries[0].Bindings[0].Strokes[0].Modifiers);
		Assert.AreEqual("F9", saved.Entries[0].Bindings[0].Strokes[2].KeyName);
		Assert.AreEqual(string.Empty, saved.Entries[0].Bindings[0].Strokes[2].Modifiers);

		// The persisted document loads into a fresh service and resolves the same chord.
		KeyBindingService reloaded = CreateChordService(saved.Clone());

		Assert.IsTrue(reloaded.TryGetCommandId(chord, null, out string? undo));
		Assert.AreEqual(TestCommand.Undo, undo);
	}

	[TestMethod]
	public async Task Apply_ChordThatRepeatsAStroke_RoundTripsThroughTheSnapshotAndShowsItsShortcutText()
	{
		KeyBindingOverrides? saved = null;

		KeyBindingService service = CreateService(saveOverrides: snapshot =>
		{
			saved = snapshot;
			return true;
		});

		var stroke = new KeyStroke(KeyCode.K, KeyModifiers.Control);
		var chord = new KeyChord(stroke, stroke);

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ApplyAsync(TestCommand.Undo, [chord]));
		Assert.AreEqual("Control+K, Control+K", service.GetShortcutText(TestCommand.Undo));

		Assert.IsNotNull(saved);
		Assert.HasCount(2, saved.Entries[0].Bindings[0].Strokes);

		KeyBindingService reloaded = CreateService(saved.Clone());

		Assert.IsTrue(reloaded.TryGetCommandId(chord, null, out string? undo));
		Assert.AreEqual(TestCommand.Undo, undo);
		Assert.IsTrue(reloaded.IsChordPrefix(stroke, null, _ => true));
	}

	/// <summary>
	/// A formatter that throws for one key, so the commit path can be exercised with a formatter failure.
	/// </summary>
	private sealed class ThrowingFormatter : IKeyDisplayTextFormatter
	{
		private readonly KeyCode _throwingKey;

		public ThrowingFormatter(KeyCode throwingKey) => _throwingKey = throwingKey;

		public string GetDisplayText(KeyStroke keyStroke, KeyLayout? layout) =>
			keyStroke.Key == _throwingKey ? throw new InvalidOperationException("The formatter failed.") : keyStroke.ToString();

		public string GetDisplayText(KeyChord keyChord, KeyLayout? layout)
		{
			var parts = new List<string>(keyChord.StrokeCount);

			foreach (KeyStroke stroke in keyChord.Strokes)
				parts.Add(GetDisplayText(stroke, layout));

			return string.Join(", ", parts);
		}
	}
}
