using Nickelony.Toolkit.KeyBindings.Testing;
using static Nickelony.Toolkit.KeyBindings.Testing.KeyBindingTestHelpers;

namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Covers the dispatcher's chord buffering: multi-stroke resolution, the pending-chord lifecycle, and the context rules
/// a buffered chord follows.
/// </summary>
[TestClass]
public sealed class KeyBindingDispatcherChordTests
{
	private static KeyStroke Ctrl(KeyCode key) => new(key, KeyModifiers.Control);

	[TestMethod]
	public void Dispatch_FirstStrokeOfAChord_ReportsPending()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateChordService());

		KeyStrokeDispatchOutcome outcome = dispatcher.Dispatch(Ctrl(KeyCode.K), null);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, outcome);
		Assert.IsTrue(dispatcher.HasPendingChord);
		Assert.AreEqual(new KeyChord(Ctrl(KeyCode.K)), dispatcher.PendingChord);
		Assert.IsEmpty(ran);
	}

	[TestMethod]
	public void Dispatch_CompletingStroke_ReportsDispatched()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateChordService());

		dispatcher.Dispatch(Ctrl(KeyCode.K), null);

		KeyStrokeDispatchOutcome outcome = dispatcher.Dispatch(Ctrl(KeyCode.S), null);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, outcome);
		Assert.IsFalse(dispatcher.HasPendingChord);
		Assert.HasCount(1, ran);
		Assert.AreEqual(TestCommand.SaveAll, ran[0]);
	}

	/// <summary>
	/// Pins a chord of three or more strokes: every stroke is buffered exactly once, so the buffer stays a valid chord
	/// while the chord is in progress and the completing stroke reaches the command.
	/// </summary>
	[TestMethod]
	public void Dispatch_ThreeStrokeChord_BuffersEachStrokeOnceAndRuns()
	{
		var catalog = new KeyBindingCatalog([
			new KeyBindingDescriptor(
				TestCommand.SaveAll,
				KeyBindingRemappingPolicy.Remappable,
				new KeyChord(Ctrl(KeyCode.K), Ctrl(KeyCode.S), Ctrl(KeyCode.F))
			),
		]);

		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateService(catalog: catalog));

		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, dispatcher.Dispatch(Ctrl(KeyCode.K), null));
		Assert.AreEqual(new KeyChord(Ctrl(KeyCode.K)), dispatcher.PendingChord);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, dispatcher.Dispatch(Ctrl(KeyCode.S), null));
		Assert.AreEqual(new KeyChord(Ctrl(KeyCode.K), Ctrl(KeyCode.S)), dispatcher.PendingChord);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.Dispatch(Ctrl(KeyCode.F), null));
		Assert.IsFalse(dispatcher.HasPendingChord);
		Assert.HasCount(1, ran);
		Assert.AreEqual(TestCommand.SaveAll, ran[0]);
	}

	[TestMethod]
	public void Dispatch_SecondChordSharingThePrefix_ResolvesToItsOwnCommand()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateChordService());

		dispatcher.Dispatch(Ctrl(KeyCode.K), null);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.Dispatch(Ctrl(KeyCode.F), null));
		Assert.AreEqual(TestCommand.Find, ran[0]);
	}

	[TestMethod]
	public void Dispatch_WrongSecondStroke_DropsThePendingChord()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateChordService());

		dispatcher.Dispatch(Ctrl(KeyCode.K), null);

		KeyStrokeDispatchOutcome outcome = dispatcher.Dispatch(new KeyStroke(KeyCode.S, KeyModifiers.None), null);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Abandoned, outcome);
		Assert.IsFalse(dispatcher.HasPendingChord);
		Assert.IsEmpty(ran);
	}

	[TestMethod]
	public void Dispatch_WrongSecondStroke_ExposesTheDroppedCombination()
	{
		(KeyBindingDispatcher dispatcher, List<string> _, List<string> _) = CreateDispatcher(CreateChordService());
		var wrongStroke = new KeyStroke(KeyCode.S, KeyModifiers.None);

		Assert.IsFalse(dispatcher.AbandonedChord.IsInitialized);

		dispatcher.Dispatch(Ctrl(KeyCode.K), null);
		dispatcher.Dispatch(wrongStroke, null);

		Assert.AreEqual(new KeyChord(Ctrl(KeyCode.K), wrongStroke), dispatcher.AbandonedChord);
	}

	[TestMethod]
	public void Dispatch_WrongSecondStrokeBoundToAnotherCommandOfTheCatalog_IsConsumedAndRunsNothing()
	{
		// Ctrl+K, Ctrl+X is no command. Ctrl+X alone is bound, but it must not run, and the host must not hand the press to the
		// control, which would cut the selection from half of a chord.
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateChordService());

		dispatcher.Dispatch(Ctrl(KeyCode.K), null);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Abandoned, dispatcher.Dispatch(Ctrl(KeyCode.Z), null));
		Assert.IsEmpty(ran);
	}

	[TestMethod]
	public void Dispatch_AStrokeWithNoChordInProgress_IsStillNotHandledWhenNothingIsBound()
	{
		(KeyBindingDispatcher dispatcher, List<string> _, List<string> _) = CreateDispatcher(CreateChordService());

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.Dispatch(new KeyStroke(KeyCode.S, KeyModifiers.None), null));
		Assert.IsFalse(dispatcher.AbandonedChord.IsInitialized);
	}

	[TestMethod]
	public void Dispatch_StrokeBoundOnItsOwnAfterTheFirstStrokeOfAChord_IsDroppedWithTheChord()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateChordService());

		dispatcher.Dispatch(Ctrl(KeyCode.K), null);

		KeyStrokeDispatchOutcome outcome = dispatcher.Dispatch(Ctrl(KeyCode.Z), null);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Abandoned, outcome);
		Assert.IsFalse(dispatcher.HasPendingChord);
		Assert.IsEmpty(ran);

		// The next press starts fresh, so the binding runs.
		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.Dispatch(Ctrl(KeyCode.Z), null));
		Assert.AreSequenceEqual([TestCommand.Undo], ran);
	}

	[TestMethod]
	public void Dispatch_SingleStrokeBinding_StillRunsWithNoPendingChord()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateChordService());

		// Control+S is not a prefix of any chord in this catalog, so it is an ordinary binding.
		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.Dispatch(Ctrl(KeyCode.S), null));
		Assert.AreEqual(TestCommand.Save, ran[0]);
	}

	[TestMethod]
	public void Dispatch_RepeatingThePendingStrokeWhereNoChordRepeatsIt_DropsThePendingChord()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateChordService());

		dispatcher.Dispatch(Ctrl(KeyCode.K), null);

		KeyStrokeDispatchOutcome outcome = dispatcher.Dispatch(Ctrl(KeyCode.K), null);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Abandoned, outcome);
		Assert.IsFalse(dispatcher.HasPendingChord);
		Assert.IsEmpty(ran);
	}

	[TestMethod]
	public void Dispatch_UninitializedStroke_LeavesThePendingChordUntouched()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateChordService());

		dispatcher.Dispatch(Ctrl(KeyCode.K), null);

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.Dispatch(default, null));
		Assert.IsTrue(dispatcher.HasPendingChord);
		Assert.IsEmpty(ran);

		// The chord is still completable after the junk stroke.
		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.Dispatch(Ctrl(KeyCode.S), null));
	}

	[TestMethod]
	public void Dispatch_CompletingStrokeWhoseCommandCannotRun_DropsTheChordWithoutRunning()
	{
		// Find can still run, so the first stroke is buffered; SaveAll cannot, so the completing stroke is not.
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(
			CreateChordService(),
			canRun: command => command != TestCommand.SaveAll
		);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, dispatcher.Dispatch(Ctrl(KeyCode.K), null));

		KeyStrokeDispatchOutcome outcome = dispatcher.Dispatch(Ctrl(KeyCode.S), null);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Abandoned, outcome);
		Assert.IsFalse(dispatcher.HasPendingChord);
		Assert.IsEmpty(ran);
	}

	[TestMethod]
	public void Dispatch_FirstStrokeOfAChord_WhenNoCommandUnderItCanRun_ReportsNotHandled()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> checkedCommands) = CreateDispatcher(
			CreateChordService(),
			canRun: _ => false
		);

		KeyStrokeDispatchOutcome outcome = dispatcher.Dispatch(Ctrl(KeyCode.K), null);

		// The stroke is left to the host, and the predicate was asked about each command the prefix could still complete.
		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, outcome);
		Assert.IsFalse(dispatcher.HasPendingChord);
		Assert.AreEqual(default, dispatcher.PendingChord);
		Assert.IsEmpty(ran);
		Assert.HasCount(2, checkedCommands);
		Assert.Contains(TestCommand.SaveAll, checkedCommands);
		Assert.Contains(TestCommand.Find, checkedCommands);
	}

	[TestMethod]
	public void Dispatch_FirstStrokeOfAChord_WhenOneCommandUnderItCanRun_ReportsPendingAndCompletesIt()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(
			CreateChordService(),
			canRun: command => command == TestCommand.Find
		);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, dispatcher.Dispatch(Ctrl(KeyCode.K), null));
		Assert.IsTrue(dispatcher.HasPendingChord);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.Dispatch(Ctrl(KeyCode.F), null));
		Assert.HasCount(1, ran);
		Assert.AreEqual(TestCommand.Find, ran[0]);
	}

	[TestMethod]
	public void Dispatch_FirstStrokeOfAChord_StopsAskingTheCommandsOnceOneCanRun()
	{
		(KeyBindingDispatcher dispatcher, List<string> _, List<string> checkedCommands) = CreateDispatcher(CreateChordService());

		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, dispatcher.Dispatch(Ctrl(KeyCode.K), null));
		Assert.HasCount(1, checkedCommands);
	}

	[TestMethod]
	public void Dispatch_StrokeInsideAChord_WhenNoCommandUnderItCanRunAnymore_DropsTheChord()
	{
		var catalog = new KeyBindingCatalog([
			new KeyBindingDescriptor(
				TestCommand.SaveAll,
				KeyBindingRemappingPolicy.Remappable,
				new KeyChord(Ctrl(KeyCode.K), Ctrl(KeyCode.S), Ctrl(KeyCode.F))
			),
		]);

		bool canRun = true;

		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateService(catalog: catalog), canRun: _ => canRun);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, dispatcher.Dispatch(Ctrl(KeyCode.K), null));

		// The host's conditions changed between the strokes, so the continuation is asked again and the chord ends.
		canRun = false;

		Assert.AreEqual(KeyStrokeDispatchOutcome.Abandoned, dispatcher.Dispatch(Ctrl(KeyCode.S), null));
		Assert.IsFalse(dispatcher.HasPendingChord);
		Assert.IsEmpty(ran);
	}

	[TestMethod]
	public void CancelPendingChord_DropsTheBufferedChordAndKeepsDispatching()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateChordService());

		dispatcher.Dispatch(Ctrl(KeyCode.K), null);
		dispatcher.CancelPendingChord();

		Assert.IsFalse(dispatcher.HasPendingChord);
		Assert.AreEqual(default, dispatcher.PendingChord);

		// Control+S is still an ordinary binding once the chord was abandoned.
		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.Dispatch(Ctrl(KeyCode.S), null));
		Assert.AreEqual(TestCommand.Save, ran[0]);
	}

	[TestMethod]
	public void CancelPendingChord_WithNoPendingChord_IsANoOp()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateChordService());

		dispatcher.CancelPendingChord();

		Assert.IsFalse(dispatcher.HasPendingChord);
		Assert.IsEmpty(ran);
	}

	// ---- Contexts ----

	[TestMethod]
	public void Dispatch_ChordDeclaredInAnotherContext_ReportsNotHandled()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateContextService());

		// E builds in the geometry context and finds in the texture context, so each context resolves its
		// own command and neither sees the other's binding.
		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.Dispatch(new KeyStroke(KeyCode.E, KeyModifiers.None), GeometryContext));
		Assert.AreEqual(TestCommand.Build, ran[0]);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.Dispatch(new KeyStroke(KeyCode.E, KeyModifiers.None), TextureContext));
		Assert.AreEqual(TestCommand.Find, ran[1]);

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.Dispatch(new KeyStroke(KeyCode.E, KeyModifiers.None), "lighting"));
		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.Dispatch(new KeyStroke(KeyCode.E, KeyModifiers.None), null));
		Assert.HasCount(2, ran);
	}

	[TestMethod]
	public void Dispatch_ContextChangeBetweenStrokes_DropsTheBufferedChordAndStartsFresh()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateModeChordService());

		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, dispatcher.Dispatch(Ctrl(KeyCode.K), GeometryContext));

		// The same chord is bound to Find in the texture context, but the buffered strokes were started in
		// the geometry context, so they are abandoned instead of completing a command the user never
		// started in texture mode. The stroke is then considered on its own.
		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.Dispatch(Ctrl(KeyCode.S), TextureContext));
		Assert.IsFalse(dispatcher.HasPendingChord);
		Assert.IsEmpty(ran);
	}

	[TestMethod]
	public void Dispatch_SameContextBetweenStrokes_CompletesTheChord()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateModeChordService());

		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, dispatcher.Dispatch(Ctrl(KeyCode.K), GeometryContext));
		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.Dispatch(Ctrl(KeyCode.S), GeometryContext));

		Assert.AreEqual(TestCommand.SaveAll, ran[0]);
	}

	[TestMethod]
	public void Dispatch_FirstStrokeOfAChord_OnlyTheCommandsOfTheActiveContextDecideWhetherItIsPending()
	{
		// The chord is bound to SaveAll in the geometry context and to Find in the texture context.
		(KeyBindingDispatcher dispatcher, List<string> _, List<string> checkedCommands) = CreateDispatcher(
			CreateModeChordService(),
			canRun: command => command == TestCommand.Find
		);

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.Dispatch(Ctrl(KeyCode.K), GeometryContext));
		Assert.IsFalse(dispatcher.HasPendingChord);
		Assert.HasCount(1, checkedCommands);
		Assert.AreEqual(TestCommand.SaveAll, checkedCommands[0]);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, dispatcher.Dispatch(Ctrl(KeyCode.K), TextureContext));
		Assert.IsTrue(dispatcher.HasPendingChord);
	}

	[TestMethod]
	public void Dispatch_FirstStrokeOfAChordThatAContextOverrideShadows_WhenTheOverridingCommandCannotRun_ReportsNotHandled()
	{
		// The geometry override takes the always-active chord of SaveAll, so SaveAll is unreachable in geometry
		// and cannot keep the first stroke pending for a completion that resolves to Find.
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(
			CreateShadowedChordService(),
			canRun: command => command == TestCommand.SaveAll
		);

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.Dispatch(Ctrl(KeyCode.K), GeometryContext));
		Assert.IsFalse(dispatcher.HasPendingChord);
		Assert.IsEmpty(ran);
	}

	[TestMethod]
	public void Dispatch_ChordThatAContextOverrideShadows_InAnotherContext_StillRunsTheAlwaysActiveCommand()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(
			CreateShadowedChordService(),
			canRun: command => command == TestCommand.SaveAll
		);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, dispatcher.Dispatch(Ctrl(KeyCode.K), TextureContext));
		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.Dispatch(Ctrl(KeyCode.S), TextureContext));
		Assert.AreEqual(TestCommand.SaveAll, ran[0]);
	}

	[TestMethod]
	public void Dispatch_ChordThatAContextOverrideShadows_WhenTheOverridingCommandCanRun_RunsIt()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateShadowedChordService());

		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, dispatcher.Dispatch(Ctrl(KeyCode.K), GeometryContext));
		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.Dispatch(Ctrl(KeyCode.S), GeometryContext));
		Assert.AreEqual(TestCommand.Find, ran[0]);
	}

	[TestMethod]
	public void Dispatch_ChordThatRepeatsItsFirstStroke_BuffersTheFirstAndRunsOnTheSecond()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateRepeatedStrokeService());

		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, dispatcher.Dispatch(Ctrl(KeyCode.K), null));
		Assert.AreEqual(new KeyChord(Ctrl(KeyCode.K)), dispatcher.PendingChord);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.Dispatch(Ctrl(KeyCode.K), null));
		Assert.IsFalse(dispatcher.HasPendingChord);
		Assert.AreSequenceEqual([TestCommand.Find], ran);
	}

	[TestMethod]
	public void Dispatch_ChordThatSharesItsPrefixWithARepeatingChord_StillResolvesToItsOwnCommand()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateRepeatedStrokeService());

		dispatcher.Dispatch(Ctrl(KeyCode.K), null);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.Dispatch(Ctrl(KeyCode.S), null));
		Assert.AreSequenceEqual([TestCommand.SaveAll], ran);
	}

	[TestMethod]
	public void Dispatch_ChordOfThreeIdenticalStrokes_BuffersTwoAndRunsOnTheThird()
	{
		var a = new KeyStroke(KeyCode.A, KeyModifiers.None);
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateRepeatedStrokeService());

		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, dispatcher.Dispatch(a, null));
		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, dispatcher.Dispatch(a, null));
		Assert.AreEqual(new KeyChord(a, a), dispatcher.PendingChord);
		Assert.IsEmpty(ran);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.Dispatch(a, null));
		Assert.IsFalse(dispatcher.HasPendingChord);
		Assert.AreSequenceEqual([TestCommand.Build], ran);
	}

	[TestMethod]
	public void Dispatch_AHeldStrokeOfARepeatingChord_RunsTheCommandOnEverySecondEvent()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateRepeatedStrokeService());

		KeyStrokeDispatchOutcome[] outcomes = [.. Enumerable.Range(0, 5).Select(_ => dispatcher.Dispatch(Ctrl(KeyCode.K), null))];

		Assert.AreSequenceEqual(
			[
				KeyStrokeDispatchOutcome.Pending,
				KeyStrokeDispatchOutcome.Dispatched,
				KeyStrokeDispatchOutcome.Pending,
				KeyStrokeDispatchOutcome.Dispatched,
				KeyStrokeDispatchOutcome.Pending,
			],

			outcomes
		);

		Assert.AreSequenceEqual([TestCommand.Find, TestCommand.Find], ran);
	}

	[TestMethod]
	public void CancelPendingChord_AfterTheFirstStrokeOfARepeatingChord_MakesTheNextStrokeStartAFreshChord()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateRepeatedStrokeService());

		dispatcher.Dispatch(Ctrl(KeyCode.K), null);
		dispatcher.CancelPendingChord();

		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, dispatcher.Dispatch(Ctrl(KeyCode.K), null));
		Assert.AreEqual(new KeyChord(Ctrl(KeyCode.K)), dispatcher.PendingChord);
		Assert.IsEmpty(ran);
	}

	[TestMethod]
	public void Dispatch_RepeatingTheStrokeOfAShadowedRepeatingChord_RunsTheOverridingCommandInItsContext()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateShadowedChordService(repeatsTheStroke: true));

		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, dispatcher.Dispatch(Ctrl(KeyCode.K), GeometryContext));
		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.Dispatch(Ctrl(KeyCode.K), GeometryContext));
		Assert.AreSequenceEqual([TestCommand.Find], ran);
	}

	[TestMethod]
	public void Dispatch_RepeatingTheStrokeOfAShadowedRepeatingChord_WhenTheOverridingCommandCannotRun_ReportsNotHandled()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(
			CreateShadowedChordService(repeatsTheStroke: true),
			canRun: command => command == TestCommand.SaveAll
		);

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.Dispatch(Ctrl(KeyCode.K), GeometryContext));
		Assert.IsEmpty(ran);
	}
}
