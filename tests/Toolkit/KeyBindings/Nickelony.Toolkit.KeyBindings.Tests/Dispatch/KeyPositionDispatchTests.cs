using Nickelony.Toolkit.KeyBindings.Testing;
using Nickelony.Toolkit.Testing;
using static Nickelony.Toolkit.KeyBindings.Testing.KeyBindingTestHelpers;

namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Covers the dispatch of a key press that reads as a stroke by character and a stroke by position, over a fake
/// keyboard that simulates QWERTY, AZERTY and QWERTZ without an operating system.
/// </summary>
[TestClass]
public sealed class KeyPositionDispatchTests
{
	private const string Forward = "MoveForward";
	private const string Left = "MoveLeft";
	private const string Back = "MoveBack";
	private const string Right = "MoveRight";

	private static KeyStroke Position(KeyCode key, KeyModifiers modifiers = KeyModifiers.None) => new(key, modifiers, KeyStrokeKind.Position);

	private static KeyStroke Character(KeyCode key, KeyModifiers modifiers = KeyModifiers.None) => new(key, modifiers);

	private static IEnumerable<KeyLayout> Layouts => [TestKeyLayouts.Qwerty, TestKeyLayouts.Azerty, TestKeyLayouts.Qwertz];

	private static (KeyBindingDispatcher Dispatcher, List<string> Ran, FakeKeyboard Keyboard) Create(
		KeyBindingCatalog catalog,
		KeyLayout layout,
		Func<string, bool>? canRun = null
	)
	{
		var keyboard = new FakeKeyboard(layout);

		var service = KeyBindingService.Create(
			catalog,
			overridesStore: new RecordingOverrideStore(),
			initialOverrides: new KeyBindingOverrides(),
			options: new KeyBindingServiceOptions { LayoutSource = keyboard }
		);

		(KeyBindingDispatcher dispatcher, List<string> ran, _) = CreateDispatcher(service, canRun);

		return (dispatcher, ran, keyboard);
	}

	private static KeyBindingCatalog CreateWasdCatalog()
	{
		return new KeyBindingCatalog([
			new KeyBindingDescriptor(Forward, KeyBindingRemappingPolicy.Remappable, Position(KeyCode.W)),
			new KeyBindingDescriptor(Left, KeyBindingRemappingPolicy.Remappable, Position(KeyCode.A)),
			new KeyBindingDescriptor(Back, KeyBindingRemappingPolicy.Remappable, Position(KeyCode.S)),
			new KeyBindingDescriptor(Right, KeyBindingRemappingPolicy.Remappable, Position(KeyCode.D)),
		]);
	}

	/// <summary>
	/// A binding by position names a place, so the keys under the left hand fire the same commands
	/// whatever they are labeled.
	/// </summary>
	[TestMethod]
	public void Dispatch_AWasdChordBoundByPosition_FiresOnTheSameFourPlacesUnderEachLayout()
	{
		foreach (KeyLayout layout in Layouts)
		{
			(KeyBindingDispatcher dispatcher, List<string> ran, FakeKeyboard keyboard) = Create(CreateWasdCatalog(), layout);

			foreach (KeyCode place in new[] { KeyCode.W, KeyCode.A, KeyCode.S, KeyCode.D })
				Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.Dispatch(keyboard.Press(place), null), place.ToString());

			Assert.AreSequenceEqual([Forward, Left, Back, Right], ran, "The commands follow the places, not the labels.");
		}
	}

	[TestMethod]
	public void Dispatch_AWasdChordBoundByPosition_DoesNotFireOnTheKeyThatTheLayoutLabelsW()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, FakeKeyboard keyboard) = Create(CreateWasdCatalog(), TestKeyLayouts.Azerty);

		// On AZERTY the cap labeled W is at the place Z, which no command holds.
		KeyPress capLabeledW = keyboard.PressKey(KeyCode.W);

		Assert.AreEqual(KeyCode.Z, capLabeledW.Position);
		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.Dispatch(capLabeledW, null));
		Assert.IsEmpty(ran);
	}

	/// <summary>
	/// A binding by character names the key that the layout labels, as Control+Z does for undo on every layout.
	/// </summary>
	[TestMethod]
	public void Dispatch_ControlZBoundByCharacter_FiresOnTheKeyThatTheLayoutLabelsZAndOnNoOther()
	{
		var catalog = new KeyBindingCatalog([
			new KeyBindingDescriptor(TestCommand.Undo, KeyBindingRemappingPolicy.Remappable, Character(KeyCode.Z, KeyModifiers.Control)),
		]);

		var expectedPlaces = new Dictionary<KeyLayout, KeyCode>
		{
			[TestKeyLayouts.Qwerty] = KeyCode.Z,
			[TestKeyLayouts.Azerty] = KeyCode.W,
			[TestKeyLayouts.Qwertz] = KeyCode.Y,
		};

		foreach ((KeyLayout layout, KeyCode place) in expectedPlaces)
		{
			(KeyBindingDispatcher dispatcher, List<string> ran, FakeKeyboard keyboard) = Create(catalog, layout);

			KeyPress press = keyboard.PressKey(KeyCode.Z, KeyModifiers.Control);

			Assert.AreEqual(place, press.Position);
			Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.Dispatch(press, null));

			foreach (KeyCode other in new[] { KeyCode.Y, KeyCode.W, KeyCode.Q, KeyCode.A }.Where(other => other != place))
			{
				Assert.AreEqual(
					KeyStrokeDispatchOutcome.NotHandled,
					dispatcher.Dispatch(keyboard.Press(other, KeyModifiers.Control), null),
					$"{layout}: {other}"
				);
			}

			Assert.AreSequenceEqual([TestCommand.Undo], ran);
		}
	}

	/// <summary>
	/// A dead key and a key with no <see cref="KeyCode"/> report a place and no key, and a binding by position
	/// can still name them.
	/// </summary>
	[TestMethod]
	public void Dispatch_APressWithAPositionAndNoKey_FiresABindingByPosition()
	{
		var catalog = new KeyBindingCatalog([
			new KeyBindingDescriptor("ToggleConsole", KeyBindingRemappingPolicy.Remappable, Position(KeyCode.Grave)),
			new KeyBindingDescriptor("Extra", KeyBindingRemappingPolicy.Remappable, Position(KeyCode.IntlBackslash, KeyModifiers.Control)),
		]);

		(KeyBindingDispatcher dispatcher, List<string> ran, _) = Create(catalog, TestKeyLayouts.German);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.Dispatch(FakeKeyboard.PressDeadKey(KeyCode.Grave), null));

		Assert.AreEqual(
			KeyStrokeDispatchOutcome.Dispatched,
			dispatcher.Dispatch(FakeKeyboard.PressDeadKey(KeyCode.IntlBackslash, KeyModifiers.Control), null)
		);

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.Dispatch(FakeKeyboard.PressDeadKey(KeyCode.Minus), null));

		Assert.AreSequenceEqual(["ToggleConsole", "Extra"], ran);
	}

	[TestMethod]
	public void Dispatch_AnUninitializedPress_IsNotHandled()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, _) = Create(CreateWasdCatalog(), TestKeyLayouts.Qwerty);

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.Dispatch(default, null));
		Assert.IsEmpty(ran);
	}

	/// <summary>
	/// A press whose position reading matches a claim of the active context and whose character reading matches
	/// an always-active claim runs the claim of the context, as a claim of the context does against an always-active
	/// claim of its own kind.
	/// </summary>
	[TestMethod]
	public void Dispatch_AContextBindingByPosition_BeatsAnAlwaysActiveBindingByCharacter()
	{
		var catalog = new KeyBindingCatalog([
			new KeyBindingDescriptor("AlwaysByCharacter", KeyBindingRemappingPolicy.Remappable, Character(KeyCode.W, KeyModifiers.Control)),

			new KeyBindingDescriptor("ContextByPosition", KeyBindingRemappingPolicy.Remappable, Position(KeyCode.Z, KeyModifiers.Control))
			{
				Context = GeometryContext,
			},
		]);

		(KeyBindingDispatcher dispatcher, List<string> ran, FakeKeyboard keyboard) = Create(catalog, TestKeyLayouts.Azerty);

		// On AZERTY the place Z holds the key W: the character reading is Control+W, the position reading Control+[Z].
		KeyPress press = keyboard.Press(KeyCode.Z, KeyModifiers.Control);

		Assert.AreEqual(KeyCode.W, press.Key);
		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.Dispatch(press, GeometryContext));

		Assert.AreEqual(
			KeyStrokeDispatchOutcome.Dispatched,
			dispatcher.Dispatch(press, null),
			"With no context only the always-active claims are probed."
		);

		Assert.AreSequenceEqual(["ContextByPosition", "AlwaysByCharacter"], ran);
	}

	[TestMethod]
	public void Dispatch_AContextBindingByCharacter_BeatsAnAlwaysActiveBindingByPosition()
	{
		var catalog = new KeyBindingCatalog([
			new KeyBindingDescriptor("AlwaysByPosition", KeyBindingRemappingPolicy.Remappable, Position(KeyCode.Z, KeyModifiers.Control)),

			new KeyBindingDescriptor("ContextByCharacter", KeyBindingRemappingPolicy.Remappable, Character(KeyCode.W, KeyModifiers.Control))
			{
				Context = GeometryContext,
			},
		]);

		(KeyBindingDispatcher dispatcher, List<string> ran, FakeKeyboard keyboard) = Create(catalog, TestKeyLayouts.Azerty);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.Dispatch(keyboard.Press(KeyCode.Z, KeyModifiers.Control), GeometryContext));
		Assert.AreSequenceEqual(["ContextByCharacter"], ran);
	}

	/// <summary>
	/// When the readings of one press are bound to different commands in one tier, the binding by character runs,
	/// and the binding by position stays reachable on a layout where the keys differ.
	/// </summary>
	[TestMethod]
	public void Dispatch_BothReadingsBoundInOneTier_RunsTheBindingByCharacter()
	{
		var catalog = new KeyBindingCatalog([
			new KeyBindingDescriptor("ByCharacter", KeyBindingRemappingPolicy.Remappable, Character(KeyCode.W, KeyModifiers.Control)),
			new KeyBindingDescriptor("ByPosition", KeyBindingRemappingPolicy.Remappable, Position(KeyCode.Z, KeyModifiers.Control)),
		]);

		(KeyBindingDispatcher azerty, List<string> ranOnAzerty, FakeKeyboard azertyKeyboard) = Create(catalog, TestKeyLayouts.Azerty);
		(KeyBindingDispatcher qwerty, List<string> ranOnQwerty, FakeKeyboard qwertyKeyboard) = Create(catalog, TestKeyLayouts.Qwerty);

		azerty.Dispatch(azertyKeyboard.Press(KeyCode.Z, KeyModifiers.Control), null);
		qwerty.Dispatch(qwertyKeyboard.Press(KeyCode.Z, KeyModifiers.Control), null);

		Assert.AreSequenceEqual(["ByCharacter"], ranOnAzerty, "On AZERTY the place Z holds the key W, which the binding by character names.");
		Assert.AreSequenceEqual(["ByPosition"], ranOnQwerty, "On QWERTY the place Z holds Z, so only the binding by position matches.");
	}

	[TestMethod]
	public void Dispatch_TheCharacterReadingBoundToACommandThatCannotRun_FallsToThePositionReading()
	{
		var catalog = new KeyBindingCatalog([
			new KeyBindingDescriptor("ByCharacter", KeyBindingRemappingPolicy.Remappable, Character(KeyCode.W, KeyModifiers.Control)),
			new KeyBindingDescriptor("ByPosition", KeyBindingRemappingPolicy.Remappable, Position(KeyCode.Z, KeyModifiers.Control)),
		]);

		(KeyBindingDispatcher dispatcher, List<string> ran, FakeKeyboard keyboard) = Create(
			catalog,
			TestKeyLayouts.Azerty,
			canRun: command => command != "ByCharacter"
		);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.Dispatch(keyboard.Press(KeyCode.Z, KeyModifiers.Control), null));
		Assert.AreSequenceEqual(["ByPosition"], ran);
	}

	/// <summary>
	/// A claim of the context shadows the always-active claim of its chord, so a context command that cannot run
	/// does not hand its chord to the other.
	/// </summary>
	[TestMethod]
	public void Dispatch_AContextClaimThatCannotRun_DoesNotFallToTheShadowedAlwaysActiveClaim()
	{
		var catalog = new KeyBindingCatalog([
			new KeyBindingDescriptor("Always", KeyBindingRemappingPolicy.Remappable, Character(KeyCode.E)),
			new KeyBindingDescriptor("Scoped", KeyBindingRemappingPolicy.Remappable, Character(KeyCode.F)) { Context = GeometryContext },
		]);

		KeyBindingOverrides overrides = CreateOverrides("Scoped", (nameof(KeyCode.E), 0));
		var keyboard = new FakeKeyboard(TestKeyLayouts.Qwerty);

		var service = KeyBindingService.Create(
			catalog,
			overridesStore: new RecordingOverrideStore(),
			initialOverrides: overrides,
			options: new KeyBindingServiceOptions { LayoutSource = keyboard }
		);

		var ran = new List<string>();

		var dispatcher = new KeyBindingDispatcher(service, new KeyBindingDispatcherHooks(command => command != "Scoped", ran.Add));

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.Dispatch(keyboard.Press(KeyCode.E), GeometryContext));
		Assert.IsEmpty(ran);
		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.Dispatch(keyboard.Press(KeyCode.E), null));

		Assert.AreSequenceEqual(["Always"], ran);
	}

	/// <summary>
	/// A chord settles one reading per stroke: the first stroke by character, the second by position, and the pending
	/// chord shows the readings that matched.
	/// </summary>
	[TestMethod]
	public void Dispatch_AChordOfTwoStrokes_SettlesOneReadingPerStroke()
	{
		var catalog = new KeyBindingCatalog([
			new KeyBindingDescriptor(
				TestCommand.SaveAll,
				KeyBindingRemappingPolicy.Remappable,
				new KeyChord(Character(KeyCode.K, KeyModifiers.Control), Position(KeyCode.W))
			),
		]);

		(KeyBindingDispatcher dispatcher, List<string> ran, FakeKeyboard keyboard) = Create(catalog, TestKeyLayouts.Azerty);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, dispatcher.Dispatch(keyboard.Press(KeyCode.K, KeyModifiers.Control), null));

		Assert.AreEqual(
			new KeyChord(Character(KeyCode.K, KeyModifiers.Control)),
			dispatcher.PendingChord,
			"The reading by character settled the first stroke."
		);

		// On AZERTY the place W holds the key Z: the reading by character is Z, which no chord continues with, so the reading by position settles.
		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.Dispatch(keyboard.Press(KeyCode.W), null));

		Assert.IsFalse(dispatcher.HasPendingChord);
		Assert.AreSequenceEqual([TestCommand.SaveAll], ran);
	}

	[TestMethod]
	public void Dispatch_ThePendingChordShowsTheReadingThatMatched_ByPositionWhenOnlyThatOneWasBound()
	{
		var catalog = new KeyBindingCatalog([
			new KeyBindingDescriptor(
				TestCommand.SaveAll,
				KeyBindingRemappingPolicy.Remappable,
				new KeyChord(Position(KeyCode.Q, KeyModifiers.Control), Character(KeyCode.S, KeyModifiers.Control))
			),
		]);

		(KeyBindingDispatcher dispatcher, _, FakeKeyboard keyboard) = Create(catalog, TestKeyLayouts.Azerty);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, dispatcher.Dispatch(keyboard.Press(KeyCode.Q, KeyModifiers.Control), null));
		Assert.AreEqual(new KeyChord(Position(KeyCode.Q, KeyModifiers.Control)), dispatcher.PendingChord);
	}

	[TestMethod]
	public void Dispatch_APressThatContinuesNoChord_ClearsThePendingChord()
	{
		var catalog = new KeyBindingCatalog([
			new KeyBindingDescriptor(
				TestCommand.SaveAll,
				KeyBindingRemappingPolicy.Remappable,
				new KeyChord(Position(KeyCode.K, KeyModifiers.Control), Position(KeyCode.S, KeyModifiers.Control))
			),
		]);

		(KeyBindingDispatcher dispatcher, List<string> ran, FakeKeyboard keyboard) = Create(catalog, TestKeyLayouts.Qwertz);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, dispatcher.Dispatch(keyboard.Press(KeyCode.K, KeyModifiers.Control), null));
		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.Dispatch(keyboard.Press(KeyCode.X, KeyModifiers.Control), null));
		Assert.IsFalse(dispatcher.HasPendingChord);

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.Dispatch(keyboard.Press(KeyCode.S, KeyModifiers.Control), null));
		Assert.IsEmpty(ran);
	}

	[TestMethod]
	public void Dispatch_AStrokeConvertedToAPress_DispatchesAsBefore()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, _) = Create(CreateWasdCatalog(), TestKeyLayouts.Azerty);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.Dispatch(Position(KeyCode.W), null));

		Assert.AreEqual(
			KeyStrokeDispatchOutcome.NotHandled,
			dispatcher.Dispatch(Character(KeyCode.W), null),
			"A stroke by character is not a stroke by position."
		);

		Assert.AreSequenceEqual([Forward], ran);
	}

	[TestMethod]
	public void Dispatch_AChainOfDispatchers_PassesThePressToTheDispatcherThatBindsIt()
	{
		var keyboard = new FakeKeyboard(TestKeyLayouts.Azerty);
		var ran = new List<string>();

		KeyBindingDispatcher Build(KeyBindingCatalog catalog)
		{
			var service = KeyBindingService.Create(
				catalog,
				overridesStore: new RecordingOverrideStore(),
				initialOverrides: new KeyBindingOverrides(),
				options: new KeyBindingServiceOptions { LayoutSource = keyboard }
			);

			return new KeyBindingDispatcher(service, new KeyBindingDispatcherHooks(_ => true, ran.Add));
		}

		KeyBindingDispatcher first = Build(
			new KeyBindingCatalog([new KeyBindingDescriptor("First", KeyBindingRemappingPolicy.Remappable, Position(KeyCode.Q))])
		);

		KeyBindingDispatcher second = Build(
			new KeyBindingCatalog([new KeyBindingDescriptor("Second", KeyBindingRemappingPolicy.Remappable, Position(KeyCode.W))])
		);

		var chain = new KeyBindingDispatcherChain([first, second]);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, chain.Dispatch(keyboard.Press(KeyCode.W), null));
		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, chain.Dispatch(keyboard.Press(KeyCode.Q), null));

		Assert.AreSequenceEqual(["Second", "First"], ran);
	}
}
