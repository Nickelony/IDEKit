using Nickelony.Toolkit.KeyBindings.Testing;
using static Nickelony.Toolkit.KeyBindings.Testing.KeyBindingTestHelpers;

namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Covers the dispatcher chain: the priority walk over several contexts, the chord rules across dispatchers,
/// and the copy of its input.
/// </summary>
[TestClass]
public sealed class KeyBindingDispatcherChainTests
{
	private static KeyStroke Ctrl(KeyCode key) => new(key, KeyModifiers.Control);

	/// <summary>
	/// Builds a service that binds a single Control-modified stroke to <see cref="TestCommand.Build"/>, so a context
	/// that must not steal a chord continuation has something of its own to run.
	/// </summary>
	private static KeyBindingService CreateSingleStrokeOwnerService(KeyCode key)
	{
		var catalog = new KeyBindingCatalog([
			new KeyBindingDescriptor(TestCommand.Build, KeyBindingRemappingPolicy.Remappable, new KeyStroke(key, KeyModifiers.Control)),
		]);

		return CreateService(catalog: catalog);
	}

	[TestMethod]
	public void Chain_FirstContextThatHandlesTheStrokeWins()
	{
		(KeyBindingDispatcher editorDispatcher, List<string> editorRan, List<string> editorChecked) = CreateDispatcher();
		(KeyBindingDispatcher globalDispatcher, List<string> globalRan, List<string> globalChecked) = CreateDispatcher();

		var chain = new KeyBindingDispatcherChain([editorDispatcher, globalDispatcher]);

		KeyStrokeDispatchOutcome outcome = chain.Dispatch(new KeyStroke(KeyCode.S, KeyModifiers.Control), null);

		// Only the highest-priority context that handles the stroke runs; the contexts behind it are not even
		// asked whether their command can run.
		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, outcome);
		Assert.AreEqual(TestCommand.Save, editorRan[0]);
		Assert.HasCount(1, editorChecked);
		Assert.IsEmpty(globalRan);
		Assert.IsEmpty(globalChecked);
	}

	[TestMethod]
	public void Chain_ContextThatCannotRunFallsThroughToTheNext()
	{
		(KeyBindingDispatcher editorDispatcher, List<string> editorRan, List<string> editorChecked) = CreateDispatcher(canRun: _ => false);

		(KeyBindingDispatcher globalDispatcher, List<string> globalRan, List<string> _) = CreateDispatcher();

		var chain = new KeyBindingDispatcherChain([editorDispatcher, globalDispatcher]);

		KeyStrokeDispatchOutcome outcome = chain.Dispatch(new KeyStroke(KeyCode.S, KeyModifiers.Control), null);

		// A context shadows the stroke only while its command can run, so the next context gets the turn and
		// the blocked one still reports the command it resolved.
		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, outcome);
		Assert.IsEmpty(editorRan);
		Assert.AreEqual(TestCommand.Save, editorChecked[0]);
		Assert.AreEqual(TestCommand.Save, globalRan[0]);
	}

	[TestMethod]
	public void Chain_FirstStrokeOfAChordNoCommandCanRun_FallsThroughToTheNextContext()
	{
		// The editor context owns a Control+K chord that cannot run, so its first stroke is not consumed and the
		// global context runs its own Control+K binding.
		(KeyBindingDispatcher editorDispatcher, List<string> editorRan, List<string> _) = CreateDispatcher(CreateChordService(), canRun: _ => false);

		(KeyBindingDispatcher globalDispatcher, List<string> globalRan, List<string> _) = CreateDispatcher(CreateSingleStrokeOwnerService(KeyCode.K));

		var chain = new KeyBindingDispatcherChain([editorDispatcher, globalDispatcher]);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, chain.Dispatch(Ctrl(KeyCode.K), null));
		Assert.IsFalse(editorDispatcher.HasPendingChord);
		Assert.IsFalse(chain.HasPendingChord);
		Assert.IsEmpty(editorRan);
		Assert.HasCount(1, globalRan);
	}

	[TestMethod]
	public void Chain_FirstStrokeOfAChordACommandCanRun_IsConsumedByTheContextThatOwnsIt()
	{
		(KeyBindingDispatcher editorDispatcher, List<string> _, List<string> _) = CreateDispatcher(CreateChordService());

		(KeyBindingDispatcher globalDispatcher, List<string> globalRan, List<string> _) = CreateDispatcher(CreateSingleStrokeOwnerService(KeyCode.K));

		var chain = new KeyBindingDispatcherChain([editorDispatcher, globalDispatcher]);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, chain.Dispatch(Ctrl(KeyCode.K), null));
		Assert.IsTrue(editorDispatcher.HasPendingChord);
		Assert.IsEmpty(globalRan);
	}

	[TestMethod]
	public void Chain_NoContextHandlesTheStroke_ReportsNotHandled()
	{
		(KeyBindingDispatcher editorDispatcher, List<string> editorRan, List<string> editorChecked) = CreateDispatcher();
		(KeyBindingDispatcher globalDispatcher, List<string> globalRan, List<string> globalChecked) = CreateDispatcher();

		var chain = new KeyBindingDispatcherChain([editorDispatcher, globalDispatcher]);

		KeyStrokeDispatchOutcome outcome = chain.Dispatch(new KeyStroke(KeyCode.Q, KeyModifiers.Control), null);

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, outcome);
		Assert.IsEmpty(editorRan);
		Assert.IsEmpty(editorChecked);
		Assert.IsEmpty(globalRan);
		Assert.IsEmpty(globalChecked);
	}

	[TestMethod]
	public void Chain_EmptyChain_ReportsNotHandled()
	{
		var chain = new KeyBindingDispatcherChain([]);
		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, chain.Dispatch(new KeyStroke(KeyCode.S, KeyModifiers.Control), null));
	}

	[TestMethod]
	public void Constructor_NullChainOrNullElement_Throws()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher();

		Assert.ThrowsExactly<ArgumentNullException>(() => new KeyBindingDispatcherChain(null!));

		// The null element is rejected when the chain is built, so no stroke can reach a dispatcher of a malformed chain.
		ArgumentNullException exception = Assert.ThrowsExactly<ArgumentNullException>(() => new KeyBindingDispatcherChain([dispatcher, null!]));

		Assert.AreEqual("dispatchers[1]", exception.ParamName);
		Assert.IsEmpty(ran);
	}

	[TestMethod]
	public void Chain_DispatchersAreCopiedWhenTheChainIsBuilt()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher();
		List<KeyBindingDispatcher> source = [dispatcher];

		var chain = new KeyBindingDispatcherChain(source);
		source.Clear();

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, chain.Dispatch(new KeyStroke(KeyCode.S, KeyModifiers.Control), null));

		Assert.HasCount(1, ran);
	}

	[TestMethod]
	public void Chain_ContinuationIsNotStolenByAHigherPriorityContext()
	{
		// The global context outranks the editor context and binds Control+S on its own, while the editor
		// context owns the chord. Starting the chord in the lower-priority context must still keep its
		// continuation away from the higher-priority one.
		(KeyBindingDispatcher globalDispatcher, List<string> globalRan, List<string> _) = CreateDispatcher(CreateSingleStrokeOwnerService(KeyCode.S));

		(KeyBindingDispatcher editorDispatcher, List<string> editorRan, List<string> _) = CreateDispatcher(CreateChordService());

		var chain = new KeyBindingDispatcherChain([globalDispatcher, editorDispatcher]);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, chain.Dispatch(Ctrl(KeyCode.K), null));
		Assert.IsTrue(editorDispatcher.HasPendingChord);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, chain.Dispatch(Ctrl(KeyCode.S), null));
		Assert.IsEmpty(globalRan);
		Assert.AreEqual(TestCommand.SaveAll, editorRan[0]);
	}

	[TestMethod]
	public void Chain_PendingChord_IsTheChordOfTheDispatcherThatHoldsOneAndDefaultOtherwise()
	{
		(KeyBindingDispatcher globalDispatcher, List<string> _, List<string> _) = CreateDispatcher(CreateSingleStrokeOwnerService(KeyCode.S));

		(KeyBindingDispatcher editorDispatcher, List<string> _, List<string> _) = CreateDispatcher(CreateChordService());

		var chain = new KeyBindingDispatcherChain([globalDispatcher, editorDispatcher]);

		Assert.AreEqual(default, chain.PendingChord);

		chain.Dispatch(Ctrl(KeyCode.K), null);

		Assert.IsTrue(chain.HasPendingChord);
		Assert.AreEqual(editorDispatcher.PendingChord, chain.PendingChord);
		Assert.AreNotEqual(default, chain.PendingChord);

		chain.CancelPendingChord();

		Assert.AreEqual(default, chain.PendingChord);
	}

	[TestMethod]
	public void Chain_ReportsAndCancelsTheChordOfAnyOfItsDispatchers()
	{
		(KeyBindingDispatcher globalDispatcher, List<string> _, List<string> _) = CreateDispatcher(CreateSingleStrokeOwnerService(KeyCode.S));

		(KeyBindingDispatcher editorDispatcher, List<string> editorRan, List<string> _) = CreateDispatcher(CreateChordService());

		var chain = new KeyBindingDispatcherChain([globalDispatcher, editorDispatcher]);
		Assert.IsFalse(chain.HasPendingChord);

		chain.Dispatch(Ctrl(KeyCode.K), null);
		Assert.IsTrue(chain.HasPendingChord);

		chain.CancelPendingChord();

		Assert.IsFalse(chain.HasPendingChord);
		Assert.IsFalse(editorDispatcher.HasPendingChord);

		// With the chord gone, the continuation is a fresh stroke that the higher-priority context owns.
		chain.Dispatch(Ctrl(KeyCode.S), null);
		Assert.IsEmpty(editorRan);
	}

	[TestMethod]
	public void Chain_WrongContinuation_IsNotOfferedToAnotherContext()
	{
		// The higher-priority context binds Control+Q, so it would happily run its own command if a wrong
		// stroke ended the chord: it must not be offered the stroke at all.
		(KeyBindingDispatcher globalDispatcher, List<string> globalRan, List<string> _) = CreateDispatcher(CreateSingleStrokeOwnerService(KeyCode.Q));

		(KeyBindingDispatcher editorDispatcher, List<string> editorRan, List<string> _) = CreateDispatcher(CreateChordService());

		var chain = new KeyBindingDispatcherChain([globalDispatcher, editorDispatcher]);

		chain.Dispatch(Ctrl(KeyCode.K), null);

		KeyStrokeDispatchOutcome outcome = chain.Dispatch(Ctrl(KeyCode.Q), null);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Abandoned, outcome);
		Assert.AreEqual(new KeyChord(Ctrl(KeyCode.K), Ctrl(KeyCode.Q)), chain.AbandonedChord);
		Assert.IsEmpty(globalRan);
		Assert.IsEmpty(editorRan);
		Assert.IsFalse(editorDispatcher.HasPendingChord);
	}

	[TestMethod]
	public void Chain_ContextChangeBetweenStrokes_AbandonsTheChordAndWalksTheChain()
	{
		// The editor context owns a chord that only exists in the geometry context, while the
		// higher-priority context binds the continuation stroke in the texture context. Switching context
		// between the two strokes must abandon the buffered chord and dispatch the stroke as a fresh one,
		// instead of letting the abandoned buffer swallow it.
		(KeyBindingDispatcher globalDispatcher, List<string> globalRan, List<string> _) = CreateDispatcher(
			CreateContextSingleStrokeService(KeyCode.S, TextureContext)
		);

		(KeyBindingDispatcher editorDispatcher, List<string> editorRan, List<string> _) = CreateDispatcher(CreateModeChordService());

		var chain = new KeyBindingDispatcherChain([globalDispatcher, editorDispatcher]);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, chain.Dispatch(Ctrl(KeyCode.K), GeometryContext));
		Assert.IsTrue(editorDispatcher.HasPendingChord);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, chain.Dispatch(Ctrl(KeyCode.S), TextureContext));

		Assert.AreEqual(TestCommand.Build, globalRan[0]);
		Assert.IsEmpty(editorRan);
		Assert.IsFalse(editorDispatcher.HasPendingChord);
	}

	/// <summary>
	/// Pins the host-misuse branch: when two dispatchers both hold a pending chord under the active context,
	/// only the first in priority order receives the stroke and the dispatchers behind it are ignored and keep
	/// their buffer.
	/// </summary>
	[TestMethod]
	public void Chain_TwoPendingChords_OnlyTheFirstMatchingDispatcherReceivesTheStroke()
	{
		(KeyBindingDispatcher first, List<string> firstRan, List<string> _) = CreateDispatcher(CreateChordService());
		(KeyBindingDispatcher second, List<string> secondRan, List<string> _) = CreateDispatcher(CreateChordService());

		var chain = new KeyBindingDispatcherChain([first, second]);

		first.Dispatch(Ctrl(KeyCode.K), GeometryContext);
		second.Dispatch(Ctrl(KeyCode.K), GeometryContext);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, chain.Dispatch(Ctrl(KeyCode.S), GeometryContext));

		Assert.AreEqual(TestCommand.SaveAll, firstRan[0]);
		Assert.IsEmpty(secondRan);
		Assert.IsFalse(first.HasPendingChord);
		Assert.IsTrue(second.HasPendingChord);
	}

	/// <summary>
	/// Pins that a pending chord is abandoned and a stroke is taken over by the first dispatcher whose pending context
	/// is the active one.
	/// </summary>
	[TestMethod]
	public void Chain_PendingUnderAnInactiveContext_IsCanceledAndTheActiveContextReceives()
	{
		(KeyBindingDispatcher inactive, List<string> inactiveRan, List<string> _) = CreateDispatcher(CreateChordService());

		(KeyBindingDispatcher active, List<string> activeRan, List<string> _) = CreateDispatcher(CreateChordService());

		var chain = new KeyBindingDispatcherChain([inactive, active]);

		inactive.Dispatch(Ctrl(KeyCode.K), GeometryContext);
		active.Dispatch(Ctrl(KeyCode.K), TextureContext);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, chain.Dispatch(Ctrl(KeyCode.S), TextureContext));

		Assert.AreEqual(TestCommand.SaveAll, activeRan[0]);
		Assert.IsEmpty(inactiveRan);
		Assert.IsFalse(inactive.HasPendingChord);
		Assert.IsFalse(active.HasPendingChord);
	}

	[TestMethod]
	public void Chain_AndDispatcher_AreInterchangeableThroughTheDispatchInterface()
	{
		(KeyBindingDispatcher single, List<string> ran, List<string> _) = CreateDispatcher();

		IKeyBindingDispatcher[] dispatchers = [single, new KeyBindingDispatcherChain([single])];

		foreach (IKeyBindingDispatcher dispatcher in dispatchers)
			Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.Dispatch(Ctrl(KeyCode.S), null));

		Assert.HasCount(2, ran);
	}

	[TestMethod]
	public void Chain_TwoCommandsOnOneChordUnderAnIndependentCondition_TheConditionPicksTheTierThatRuns()
	{
		// Each tier is a catalog of its own, so the same chord is no conflict, and the condition lives in the predicate of the higher tier.
		var popupTier = new KeyBindingCatalog([new KeyBindingDescriptor(TestCommand.Build, KeyBindingRemappingPolicy.Remappable, Ctrl(KeyCode.R))]);
		var editorTier = new KeyBindingCatalog([new KeyBindingDescriptor(TestCommand.Find, KeyBindingRemappingPolicy.Remappable, Ctrl(KeyCode.R))]);

		bool isPopupOpen = false;

		(KeyBindingDispatcher popup, List<string> popupRan, _) = CreateDispatcher(CreateService(catalog: popupTier), canRun: _ => isPopupOpen);
		(KeyBindingDispatcher editor, List<string> editorRan, _) = CreateDispatcher(CreateService(catalog: editorTier));

		var chain = new KeyBindingDispatcherChain([popup, editor]);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, chain.Dispatch(Ctrl(KeyCode.R), context: null));
		Assert.AreSequenceEqual([TestCommand.Find], [.. editorRan]);
		Assert.IsEmpty(popupRan);

		isPopupOpen = true;

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, chain.Dispatch(Ctrl(KeyCode.R), context: null));
		Assert.AreSequenceEqual([TestCommand.Build], [.. popupRan]);
		Assert.AreSequenceEqual([TestCommand.Find], [.. editorRan]);
	}
}
