using System.Windows.Input;
using Nickelony.Toolkit.KeyBindings.Testing;
using static Nickelony.Toolkit.KeyBindings.Testing.KeyBindingTestHelpers;

namespace Nickelony.Toolkit.KeyBindings.Wpf.Tests;

/// <summary>
/// Covers the conversion of a WPF key event to a key press, and the dispatch of that press
/// through <c>HandleKeyDown</c>.
/// </summary>
[STATestClass]
public sealed class KeyEventArgsToKeyPressTests
{
	private const nint UsLayout = 0x04090409;

	private static readonly FakeWindowsKeyboard s_keyboard = new(UsLayout);

	private static KeyPress? Read(KeyEventArgs e) => KeyEventArgsExtensions.ReadKeyPress(e, default, s_keyboard.Primitives);

	private static KeyStroke Position(KeyCode key, KeyModifiers modifiers = KeyModifiers.None) => new(key, modifiers, KeyStrokeKind.Position);

	[TestMethod]
	public void ReadKeyPress_ALetterWithModifiers_CarriesTheKeyAndThePlace()
	{
		KeyPress? press = Read(TestKeyEvents.CreateKeyDown(Key.W, Key.LeftCtrl, Key.LeftShift));

		Assert.IsNotNull(press);
		Assert.AreEqual(KeyCode.W, press.Value.Key);
		Assert.AreEqual(KeyCode.W, press.Value.Position);
		Assert.AreEqual(KeyModifiers.Control | KeyModifiers.Shift, press.Value.Modifiers);
	}

	[TestMethod]
	public void ReadKeyPress_AKeyThatSitsAtNoPlace_CarriesTheKeyAlone()
	{
		KeyPress? press = Read(TestKeyEvents.CreateKeyDown(Key.F9));

		Assert.IsNotNull(press);
		Assert.AreEqual(KeyCode.F9, press.Value.Key);
		Assert.IsNull(press.Value.Position);
	}

	[TestMethod]
	public void ReadKeyPress_AModifierAlone_IsNull() => Assert.IsNull(Read(TestKeyEvents.CreateKeyDown(Key.LeftCtrl)));

	/// <summary>
	/// A key that an input method processed has no key of the model, so the press keeps the place alone,
	/// taken from the processed key.
	/// </summary>
	[TestMethod]
	public void ReadKeyPress_AnImeProcessedKey_CarriesThePlaceAlone()
	{
		KeyEventArgs args = TestKeyEvents.CreateKeyDown(Key.A, Key.LeftCtrl);
		WpfInternalsTestHelpers.MarkImeProcessed(args);

		KeyPress? press = Read(args);

		Assert.AreEqual(Key.ImeProcessed, args.Key);
		Assert.IsNotNull(press);
		Assert.IsNull(press.Value.Key);
		Assert.AreEqual(KeyCode.A, press.Value.Position);
	}

	/// <summary>A key pressed while the accent of a dead key is pending reads with its key and its place, like any key.</summary>
	[TestMethod]
	public void ReadKeyPress_AKeyPressedWhileAnAccentIsPending_CarriesTheKeyAndThePlace()
	{
		KeyEventArgs args = TestKeyEvents.CreateKeyDown(Key.Oem3);
		WpfInternalsTestHelpers.MarkDeadCharProcessed(args);

		var keyboard = new FakeWindowsKeyboard(UsLayout);

		KeyPress? press = KeyEventArgsExtensions.ReadKeyPress(args, default, keyboard.Primitives);

		Assert.AreEqual(Key.DeadCharProcessed, args.Key);
		Assert.AreEqual(Key.Oem3, args.DeadCharProcessedKey);
		Assert.IsNotNull(press);
		Assert.AreEqual(KeyCode.Grave, press.Value.Key);
		Assert.AreEqual(KeyCode.Grave, press.Value.Position);
	}

	[TestMethod]
	public void ReadKeyPress_ASystemKeyEvent_NormalizesToTheUnderlyingKey()
	{
		KeyEventArgs args = TestKeyEvents.CreateKeyDown(Key.Q);
		WpfInternalsTestHelpers.MarkSystem(args);

		KeyPress? press = Read(args);

		Assert.IsNotNull(press);
		Assert.AreEqual(KeyCode.Q, press.Value.Key);
		Assert.AreEqual(KeyCode.Q, press.Value.Position);
	}

	[TestMethod]
	public void ToKeyPress_NullEvent_Throws()
	{
		KeyEventArgs? args = null;
		Assert.ThrowsExactly<ArgumentNullException>(() => args!.ToKeyPress());
	}

	[TestMethod]
	public void IsAltGr_AKeyPressedWhileAnAccentIsPendingUnderAltGr_IsAltGr()
	{
		KeyEventArgs args = TestKeyEvents.CreateKeyDown(Key.E, Key.LeftCtrl, Key.RightAlt);
		WpfInternalsTestHelpers.MarkDeadCharProcessed(args);

		Assert.IsTrue(args.IsAltGr(), "The filter reads the key that the mark hides.");
	}

	[TestMethod]
	public void HandleKeyDown_AKeyPressedWhileAnAccentIsPendingBoundByPosition_DispatchesAndTheCallerMarksTheEventHandled()
	{
		KeyBindingDispatcher dispatcher = CreateDispatcher(CreateGraveService()).Dispatcher;

		KeyEventArgs args = TestKeyEvents.CreateKeyDown(Key.Oem3);
		WpfInternalsTestHelpers.MarkDeadCharProcessed(args);

		KeyStrokeDispatchOutcome outcome = KeyBindingDispatcherExtensions.HandleKeyDownCore(
			dispatcher,
			e: args,
			context: null,
			options: null,
			readPress: Read
		);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, outcome);
	}

	[TestMethod]
	public void HandleKeyDown_APositionBindingAndALayoutThatMovesTheKey_DispatchesByTheScanCode()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, _) = CreateDispatcher(CreateGraveService());

		// On this layout the virtual key W sits at the place of the grave key, so the press of W is a press of that place.
		const nint movedLayout = 0x04120412;

		FakeWindowsKeyboard keyboard = new FakeWindowsKeyboard(UsLayout).AddUsLayout(movedLayout);

		keyboard
			.SetPlace(handle: movedLayout, position: KeyCode.Grave, virtualKey: 0x57)
			.SetPlace(handle: movedLayout, position: KeyCode.W, virtualKey: 0xC0);

		keyboard.Active = movedLayout;

		KeyStrokeDispatchOutcome outcome = KeyBindingDispatcherExtensions.HandleKeyDownCore(
			dispatcher,
			e: TestKeyEvents.CreateKeyDown(Key.W),
			context: null,
			options: null,
			readPress: e => KeyEventArgsExtensions.ReadKeyPress(e, message: default, primitives: keyboard.Primitives)
		);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, outcome);
		Assert.AreSequenceEqual([TestCommand.Build], ran);
	}

	/// <summary>
	/// An unmodified key during a composition belongs to the input method, and a position binding must not take letters
	/// out of it.
	/// </summary>
	[TestMethod]
	public void HandleKeyDown_AnImeProcessedPressWithNoModifier_IsNotDispatched()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, _) = CreateDispatcher(CreateGraveService());

		KeyEventArgs args = TestKeyEvents.CreateKeyDown(Key.Oem3);
		WpfInternalsTestHelpers.MarkImeProcessed(args);

		Assert.AreEqual(
			KeyStrokeDispatchOutcome.NotHandled,
			KeyBindingDispatcherExtensions.HandleKeyDownCore(dispatcher, e: args, context: null, options: null, readPress: Read)
		);

		Assert.IsEmpty(ran);
	}

	[TestMethod]
	public void HandleKeyDown_AnImeProcessedPressWithAModifierOtherThanShift_IsDispatched()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, _) = CreateDispatcher(CreateGraveService(KeyModifiers.Control));

		KeyEventArgs args = TestKeyEvents.CreateKeyDown(Key.Oem3, Key.LeftCtrl);
		WpfInternalsTestHelpers.MarkImeProcessed(args);

		Assert.AreEqual(
			KeyStrokeDispatchOutcome.Dispatched,
			KeyBindingDispatcherExtensions.HandleKeyDownCore(dispatcher, e: args, context: null, options: null, readPress: Read)
		);

		Assert.AreSequenceEqual([TestCommand.Build], ran);
	}

	[TestMethod]
	public void HandleKeyDown_AnImeProcessedPressWithShiftOnly_IsNotDispatched()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, _) = CreateDispatcher(CreateGraveService(KeyModifiers.Shift));

		KeyEventArgs args = TestKeyEvents.CreateKeyDown(Key.Oem3, Key.LeftShift);
		WpfInternalsTestHelpers.MarkImeProcessed(args);

		Assert.AreEqual(
			KeyStrokeDispatchOutcome.NotHandled,
			KeyBindingDispatcherExtensions.HandleKeyDownCore(dispatcher, e: args, context: null, options: null, readPress: Read)
		);

		Assert.IsEmpty(ran);
	}

	/// <summary>
	/// The memory of the repeat compares presses by value, so the repeat of a consumed press by position reports
	/// the outcome of that press.
	/// </summary>
	[TestMethod]
	public void HandleKeyDown_TheRepeatOfAConsumedPressByPosition_ReportsTheOutcomeOfThePress()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, _) = CreateDispatcher(CreateGraveService());

		KeyEventArgs first = TestKeyEvents.CreateKeyDown(Key.Oem3);
		KeyEventArgs repeat = TestKeyEvents.CreateKeyDown(Key.Oem3);

		WpfInternalsTestHelpers.MarkRepeat(repeat);

		Assert.AreEqual(
			KeyStrokeDispatchOutcome.Dispatched,
			KeyBindingDispatcherExtensions.HandleKeyDownCore(dispatcher, e: first, context: null, options: null, readPress: Read)
		);

		Assert.AreEqual(
			KeyStrokeDispatchOutcome.Dispatched,
			KeyBindingDispatcherExtensions.HandleKeyDownCore(dispatcher, e: repeat, context: null, options: null, readPress: Read)
		);

		Assert.AreSequenceEqual([TestCommand.Build], ran, "The repeat runs the command no second time.");
	}

	private static KeyBindingService CreateGraveService(KeyModifiers modifiers = KeyModifiers.None)
	{
		return CreateService(
			catalog: new KeyBindingCatalog([
				new KeyBindingDescriptor(TestCommand.Build, KeyBindingRemappingPolicy.Remappable, Position(KeyCode.Grave, modifiers)),
			])
		);
	}
}
