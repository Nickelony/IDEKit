using System.Windows.Controls;
using System.Windows.Input;
using Nickelony.Toolkit.KeyBindings.Testing;

using static Nickelony.Toolkit.KeyBindings.Testing.KeyBindingTestHelpers;

namespace Nickelony.Toolkit.KeyBindings.Wpf.Tests;

/// <summary>
/// Covers the reading of a key pressed while the accent of a dead key is pending, which WPF reports as
/// <see cref="Key.DeadCharProcessed"/> with the key in <see cref="KeyEventArgs.DeadCharProcessedKey"/>, and of the
/// press of the dead key itself, which carries its own key.
/// </summary>
/// <remarks>
/// WPF marks every key pressed after a dead key that nobody consumed, until a key types a character, so the tests build
/// the marked event for the key after the accent: a letter, a key with no place, and a modifier. The dead key itself is
/// an ordinary event, built with the virtual key that the layouts KBDFR, KBDGR and KBDUSX give it.
/// </remarks>
[STATestClass]
public sealed class KeysPressedWhileAnAccentIsPendingTests
{
	private const nint LayoutHandle = 0x04090409;

	[TestMethod]
	public void GetPressedKey_APlainKey_IsTheKeyOfTheEvent() => Assert.AreEqual(Key.F5, TestKeyEvents.CreateKeyDown(Key.F5).GetPressedKey());

	[TestMethod]
	public void GetPressedKey_ASystemKey_IsTheSystemKey()
	{
		KeyEventArgs args = TestKeyEvents.CreateKeyDown(Key.Q);

		WpfInternalsTestHelpers.MarkSystem(args);

		Assert.AreEqual(Key.System, args.Key);
		Assert.AreEqual(Key.Q, args.GetPressedKey());
	}

	[TestMethod]
	public void GetPressedKey_AKeyPressedWhileAnAccentIsPending_IsTheKeyThatTheMarkHides()
	{
		KeyEventArgs args = CreatePendingAccentKey(Key.Delete);

		Assert.AreEqual(Key.DeadCharProcessed, args.Key);
		Assert.AreEqual(Key.Delete, args.GetPressedKey());
	}

	[TestMethod]
	public void GetPressedKey_AnImeProcessedKey_StaysImeProcessed()
	{
		KeyEventArgs args = TestKeyEvents.CreateKeyDown(Key.A);

		WpfInternalsTestHelpers.MarkImeProcessed(args);

		Assert.AreEqual(Key.ImeProcessed, args.GetPressedKey());
	}

	[TestMethod]
	public void GetPressedKey_NullEvent_Throws()
	{
		KeyEventArgs? args = null;
		Assert.ThrowsExactly<ArgumentNullException>(() => args!.GetPressedKey());
	}

	// French AZERTY: the circumflex is VK_OEM_6 (0xDD) on the key right of P, where US QWERTY has the left bracket.
	[TestMethod]
	public void HandleKeyDown_TheFrenchCircumflexKeyItself_DispatchesABindingByCharacter()
	{
		FakeWindowsKeyboard keyboard = CreateLayout((KeyCode.LeftBracket, 0xDD), (KeyCode.RightBracket, 0xBA));
		AssertTheDeadKeyItselfDispatches(keyboard, Key.OemCloseBrackets, KeyCode.RightBracket);
	}

	// German QWERTZ: the circumflex is VK_OEM_5 (0xDC) on the key left of 1, where US QWERTY has the grave.
	[TestMethod]
	public void HandleKeyDown_TheGermanCircumflexKeyItself_DispatchesABindingByCharacter()
	{
		FakeWindowsKeyboard keyboard = CreateLayout((KeyCode.Grave, 0xDC), (KeyCode.Backslash, 0xBF));
		AssertTheDeadKeyItselfDispatches(keyboard, Key.OemPipe, KeyCode.Backslash);
	}

	// German QWERTZ: the acute is VK_OEM_6 (0xDD) on the key right of the sharp s, where US QWERTY has the equals sign.
	[TestMethod]
	public void HandleKeyDown_TheGermanAcuteKeyItself_DispatchesABindingByCharacter()
	{
		FakeWindowsKeyboard keyboard = CreateLayout((KeyCode.Equals, 0xDD), (KeyCode.RightBracket, 0xBB));
		AssertTheDeadKeyItselfDispatches(keyboard, Key.OemCloseBrackets, KeyCode.RightBracket);
	}

	// US-International: the grave and the tilde are VK_OEM_3 (0xC0), the key that the US layout has at the grave place.
	[TestMethod]
	public void HandleKeyDown_TheUsInternationalGraveKeyItself_DispatchesABindingByCharacter() =>
		AssertTheDeadKeyItselfDispatches(CreateLayout(), Key.OemTilde, KeyCode.Grave);

	// US-International: the quote is VK_OEM_7 (0xDE), the key that the US layout has at the apostrophe place.
	[TestMethod]
	public void HandleKeyDown_TheUsInternationalQuoteKeyItself_DispatchesABindingByCharacter() =>
		AssertTheDeadKeyItselfDispatches(CreateLayout(), Key.OemQuotes, KeyCode.Apostrophe);

	// On AZERTY the key that types A sits at the place of Q, so the key and the place differ.
	[TestMethod]
	public void HandleKeyDown_ALetterThatDiffersFromItsPlace_DispatchesItsBindingByCharacterAndByPosition()
	{
		FakeWindowsKeyboard keyboard = CreateLayout((KeyCode.Q, 0x41), (KeyCode.A, 0x51));

		var byCharacter = new Session(keyboard, new KeyStroke(KeyCode.A, KeyModifiers.None));

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, byCharacter.Press(CreatePendingAccentKey(Key.A)));
		Assert.AreSequenceEqual([TestCommand.Build], byCharacter.Ran);

		var byPosition = new Session(keyboard, new KeyStroke(KeyCode.Q, KeyModifiers.None, KeyStrokeKind.Position));

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, byPosition.Press(CreatePendingAccentKey(Key.A)));
		Assert.AreSequenceEqual([TestCommand.Build], byPosition.Ran);
	}

	// These keys sit at no place of the position set, so only their key can name them.
	[TestMethod]
	[DataRow(Key.F5, KeyCode.F5)]
	[DataRow(Key.Left, KeyCode.Left)]
	[DataRow(Key.Delete, KeyCode.Delete)]
	[DataRow(Key.Escape, KeyCode.Escape)]
	public void HandleKeyDown_AKeyWithNoPlace_DispatchesItsBindingWhileAnAccentIsPending(Key key, KeyCode bound)
	{
		var session = new Session(CreateLayout(), new KeyStroke(bound, KeyModifiers.None));

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, session.Press(CreatePendingAccentKey(key)));
		Assert.AreSequenceEqual([TestCommand.Build], session.Ran);
	}

	[TestMethod]
	public void HandleKeyDown_TheSameKeyWithNoPlaceTwice_DispatchesBothPresses()
	{
		var session = new Session(CreateLayout(), new KeyStroke(KeyCode.F5, KeyModifiers.None));

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, session.Press(CreatePendingAccentKey(Key.F5)));
		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, session.Press(CreatePendingAccentKey(Key.F5)));
		Assert.AreSequenceEqual([TestCommand.Build, TestCommand.Build], session.Ran);
	}

	[TestMethod]
	public void HandleKeyDown_ModifiersHeldWithAKeyPressedWhileAnAccentIsPending_CarryOver()
	{
		FakeWindowsKeyboard keyboard = CreateLayout();
		var shifted = new Session(keyboard, new KeyStroke(KeyCode.F5, KeyModifiers.Shift));

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, shifted.Press(CreatePendingAccentKey(Key.F5, Key.LeftShift)));
		Assert.AreSequenceEqual([TestCommand.Build], shifted.Ran);

		var controlled = new Session(keyboard, new KeyStroke(KeyCode.F5, KeyModifiers.Control));

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, controlled.Press(CreatePendingAccentKey(Key.F5, Key.LeftShift)));
		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, controlled.Press(CreatePendingAccentKey(Key.F5, Key.LeftCtrl)));
		Assert.AreSequenceEqual([TestCommand.Build], controlled.Ran);
	}

	[TestMethod]
	public void HandleKeyDown_AModifierPressedWhileAnAccentIsPending_IsNotHandled()
	{
		var session = new Session(CreateLayout(), new KeyStroke(KeyCode.F5, KeyModifiers.Shift));
		KeyEventArgs args = CreatePendingAccentKey(Key.LeftShift, Key.LeftShift);

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, session.Press(args));
		Assert.IsFalse(args.Handled);
		Assert.IsEmpty(session.Ran);
	}

	[TestMethod]
	public void HandleKeyDown_AKeyWithNoBindingWhileAnAccentIsPending_IsNotHandledSoTheAccentComposes()
	{
		var session = new Session(CreateLayout(), new KeyStroke(KeyCode.F9, KeyModifiers.None));
		KeyEventArgs args = CreatePendingAccentKey(Key.E);

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, session.Press(args));
		Assert.IsFalse(args.Handled, "The call reports the outcome, and the host leaves the event alone so that the key composes.");
		Assert.IsEmpty(session.Ran);
	}

	[TestMethod]
	public void HandleKeyDown_TheRepeatOfAConsumedKeyPressedWhileAnAccentIsPending_ReportsTheOutcomeOfThePress()
	{
		var session = new Session(CreateLayout(), new KeyStroke(KeyCode.F5, KeyModifiers.None));
		KeyEventArgs repeat = CreatePendingAccentKey(Key.F5);

		WpfInternalsTestHelpers.MarkRepeat(repeat);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, session.Press(CreatePendingAccentKey(Key.F5)));
		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, session.Press(repeat));
		Assert.AreSequenceEqual([TestCommand.Build], session.Ran, "The repeat runs the command no second time.");
	}

	[TestMethod]
	public void HandleKeyDown_AnAltGrKeyPressedWhileAnAccentIsPending_IsIgnoredUnlessTheOptionLetsItThrough()
	{
		FakeWindowsKeyboard keyboard = CreateLayout();
		var stroke = new KeyStroke(KeyCode.E, KeyModifiers.Control | KeyModifiers.Alt);

		var ignoring = new Session(keyboard, stroke);

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, ignoring.Press(CreatePendingAccentKey(Key.E, Key.LeftCtrl, Key.RightAlt)));
		Assert.IsEmpty(ignoring.Ran);

		var allowing = new Session(keyboard, stroke);

		Assert.AreEqual(
			KeyStrokeDispatchOutcome.Dispatched,
			allowing.Press(CreatePendingAccentKey(Key.E, Key.LeftCtrl, Key.RightAlt), new KeyDownHandlingOptions { IgnoreAltGr = false })
		);

		Assert.AreSequenceEqual([TestCommand.Build], allowing.Ran);
	}

	/// <summary>
	/// The reading of the key behind the mark belongs to <see cref="Key.DeadCharProcessed"/> alone: the press of an input
	/// method has no key of the model, so a binding by character never takes it.
	/// </summary>
	[TestMethod]
	public void HandleKeyDown_AnImeProcessedPressUnderControl_IsNotDispatchedToABindingByCharacter()
	{
		var session = new Session(CreateLayout(), new KeyStroke(KeyCode.Grave, KeyModifiers.Control));
		KeyEventArgs args = TestKeyEvents.CreateKeyDown(Key.OemTilde, Key.LeftCtrl);

		WpfInternalsTestHelpers.MarkImeProcessed(args);

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, session.Press(args));
		Assert.IsEmpty(session.Ran);
	}

	[TestMethod]
	public void HandleKeyDown_ADeadKeyBoundOnTheHostInATextBox_IsConsumedAndAnUnboundOneStaysUnhandled()
	{
		var ran = new List<string>();
		TextBox textBox = CreateHost(ran, new KeyStroke(KeyCode.Grave, KeyModifiers.None));

		KeyEventArgs bound = RaisePreview(textBox, TestKeyEvents.CreateKeyDown(Key.OemTilde));

		Assert.IsTrue(bound.Handled);
		Assert.AreSequenceEqual([TestCommand.Build], ran);

		KeyEventArgs unbound = RaisePreview(textBox, TestKeyEvents.CreateKeyDown(Key.OemQuotes));

		Assert.IsFalse(unbound.Handled);
	}

	[TestMethod]
	public void ToKeyStroke_AKeyPressedWhileAnAccentIsPending_IsTheStrokeOfThatKey() =>
		Assert.AreEqual(new KeyStroke(KeyCode.F5, KeyModifiers.Shift), CreatePendingAccentKey(Key.F5, Key.LeftShift).ToKeyStroke());

	[TestMethod]
	public void ReadKeyPress_AKeyPressedWhileAnAccentIsPending_CarriesTheKeyAndThePlace()
	{
		var keyboard = new FakeWindowsKeyboard(LayoutHandle);

		KeyPress? press = KeyEventArgsExtensions.ReadKeyPress(CreatePendingAccentKey(Key.Oem3), default, keyboard.Primitives);

		Assert.IsNotNull(press);
		Assert.AreEqual(KeyCode.Grave, press.Value.Key);
		Assert.AreEqual(KeyCode.Grave, press.Value.Position);
	}

	[TestMethod]
	public void Record_TheCharacterKindOnAKeyPressedWhileAnAccentIsPending_RecordsTheKey()
	{
		var recorder = new KeyChordRecorder();
		KeyEventArgs args = CreatePendingAccentKey(Key.F5, Key.LeftCtrl);

		Assert.AreEqual(KeyChordRecordOutcome.Recorded, recorder.Record(args));
		Assert.AreEqual(new KeyChord(new KeyStroke(KeyCode.F5, KeyModifiers.Control)), recorder.Draft);
		Assert.IsTrue(args.Handled);
	}

	[TestMethod]
	public void Record_EscapeWhileAnAccentIsPending_Cancels()
	{
		var recorder = new KeyChordRecorder();

		recorder.Record(TestKeyEvents.CreateKeyDown(Key.K, Key.LeftCtrl));

		Assert.AreEqual(KeyChordRecordOutcome.Canceled, recorder.Record(CreatePendingAccentKey(Key.Escape)));
		Assert.IsFalse(recorder.Draft.IsInitialized);
	}

	[TestMethod]
	public void TheDetector_TwoCleanTapsOfShiftWhileAnAccentIsPending_GiveTheDoubleTapStroke()
	{
		var detector = new ModifierDoubleTapDetector();

		// WPF marks only the key-down, never the key-up, so the key-ups are plain events.
		detector.HandleKeyDown(CreatePendingAccentKey(Key.LeftShift));

		Assert.IsNull(detector.HandleKeyUp(TestKeyEvents.CreateKeyDown(Key.LeftShift)));

		detector.HandleKeyDown(CreatePendingAccentKey(Key.RightShift));

		Assert.AreEqual(new KeyStroke(KeyCode.ShiftDoubleTap, KeyModifiers.None), detector.HandleKeyUp(TestKeyEvents.CreateKeyDown(Key.RightShift)));
	}

	private static void AssertTheDeadKeyItselfDispatches(FakeWindowsKeyboard keyboard, Key key, KeyCode boundCharacter)
	{
		var session = new Session(keyboard, new KeyStroke(boundCharacter, KeyModifiers.None));

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, session.Press(TestKeyEvents.CreateKeyDown(key)));
		Assert.AreSequenceEqual([TestCommand.Build], session.Ran);
	}

	/// <summary>Creates the key-down of a key pressed while an accent is pending, which WPF reports as <see cref="Key.DeadCharProcessed"/>.</summary>
	private static KeyEventArgs CreatePendingAccentKey(Key key, params Key[] downModifierKeys)
	{
		KeyEventArgs args = TestKeyEvents.CreateKeyDown(key, downModifierKeys);

		WpfInternalsTestHelpers.MarkDeadCharProcessed(args);

		Assert.AreEqual(Key.DeadCharProcessed, args.Key);
		Assert.AreEqual(key, args.DeadCharProcessedKey);

		return args;
	}

	/// <summary>Creates a US QWERTY keyboard whose given places carry the virtual keys of another layout.</summary>
	private static FakeWindowsKeyboard CreateLayout(params (KeyCode Position, uint VirtualKey)[] places)
	{
		var keyboard = new FakeWindowsKeyboard(LayoutHandle);

		foreach ((KeyCode position, uint virtualKey) in places)
			keyboard.SetPlace(LayoutHandle, position, virtualKey);

		return keyboard;
	}

	private static KeyBindingService CreateBoundService(KeyStroke stroke)
	{
		return CreateService(
			catalog: new KeyBindingCatalog([new KeyBindingDescriptor(TestCommand.Build, KeyBindingRemappingPolicy.Remappable, stroke)])
		);
	}

	/// <summary>
	/// Builds a text box under a host element whose preview handler marks the event handled unless the dispatcher
	/// reports it not handled, the handler a host puts on its window to run its commands before a focused control sees the key.
	/// </summary>
	private static TextBox CreateHost(List<string> ran, KeyStroke stroke)
	{
		(KeyBindingDispatcher dispatcher, _, _) = CreateDispatcher(CreateBoundService(stroke), run: ran.Add);

		var textBox = new TextBox();
		var host = new Grid { Children = { textBox } };

		textBox.ApplyTemplate();

		host.PreviewKeyDown += (_, e) =>
		{
			if (dispatcher.HandleKeyDown(e, context: null) != KeyStrokeDispatchOutcome.NotHandled)
				e.Handled = true;
		};

		return textBox;
	}

	private static KeyEventArgs RaisePreview(TextBox textBox, KeyEventArgs preview)
	{
		preview.RoutedEvent = Keyboard.PreviewKeyDownEvent;
		preview.Source = textBox;

		textBox.RaiseEvent(preview);

		return preview;
	}

	/// <summary>A dispatcher over one binding, which reads each press through the fake keyboard and records the commands that ran.</summary>
	private sealed class Session
	{
		private readonly KeyBindingDispatcher _dispatcher;
		private readonly FakeWindowsKeyboard _keyboard;

		internal Session(FakeWindowsKeyboard keyboard, KeyStroke stroke)
		{
			_keyboard = keyboard;
			(_dispatcher, Ran, _) = CreateDispatcher(CreateBoundService(stroke));
		}

		internal List<string> Ran { get; }

		internal KeyStrokeDispatchOutcome Press(KeyEventArgs args, KeyDownHandlingOptions? options = null)
		{
			return KeyBindingDispatcherExtensions.HandleKeyDownCore(
				dispatcher: _dispatcher,
				e: args,
				context: null,
				options,
				readPress: e => KeyEventArgsExtensions.ReadKeyPress(e, message: default, primitives: _keyboard.Primitives)
			);
		}
	}
}
