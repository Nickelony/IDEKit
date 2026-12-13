using Avalonia.Controls;
using Avalonia.Input;
using Nickelony.Toolkit.KeyBindings.Testing;
using static Nickelony.Toolkit.KeyBindings.Testing.KeyBindingTestHelpers;
using AvaloniaKeyModifiers = Avalonia.Input.KeyModifiers;

namespace Nickelony.Toolkit.KeyBindings.Avalonia.Tests;

/// <summary>
/// Covers the conversion of an Avalonia key event to a key press, and the dispatch, the repeat gate and the recorder
/// that work on the press.
/// </summary>
[TestClass]
public sealed class KeyEventArgsToKeyPressTests
{
	private static KeyStroke Position(KeyCode key, KeyModifiers modifiers = KeyModifiers.None) => new(key, modifiers, KeyStrokeKind.Position);

	private static KeyBindingService CreateService(KeyStroke stroke)
	{
		return KeyBindingTestHelpers.CreateService(
			catalog: new KeyBindingCatalog([new KeyBindingDescriptor(TestCommand.Build, KeyBindingRemappingPolicy.Remappable, stroke)])
		);
	}

	[TestMethod]
	public void ToKeyPress_ALetterWithModifiers_CarriesTheKeyAndThePlace()
	{
		var press = TestKeyEvents.CreateKeyDown(Key.W, AvaloniaKeyModifiers.Control, physicalKey: PhysicalKey.W).ToKeyPress();

		Assert.IsNotNull(press);
		Assert.AreEqual(KeyCode.W, press.Value.Key);
		Assert.AreEqual(KeyCode.W, press.Value.Position);
		Assert.AreEqual(KeyModifiers.Control, press.Value.Modifiers);
	}

	/// <summary>
	/// On AZERTY the cap labeled Z sits at the place of W: the key follows the layout and the place does not.
	/// </summary>
	[TestMethod]
	public void ToKeyPress_TheKeyOfAnotherLayout_CarriesTheKeyOfTheLayoutAndThePlaceOfTheKeyboard()
	{
		var press = TestKeyEvents.CreateKeyDown(Key.Z, physicalKey: PhysicalKey.W).ToKeyPress();

		Assert.IsNotNull(press);
		Assert.AreEqual(KeyCode.Z, press.Value.Key);
		Assert.AreEqual(KeyCode.W, press.Value.Position);
	}

	[TestMethod]
	public void ToKeyPress_AKeyThatSitsAtNoPlace_CarriesTheKeyAlone()
	{
		var press = TestKeyEvents.CreateKeyDown(Key.F9, physicalKey: PhysicalKey.F9).ToKeyPress();

		Assert.IsNotNull(press);
		Assert.AreEqual(KeyCode.F9, press.Value.Key);
		Assert.IsNull(press.Value.Position);
	}

	[TestMethod]
	public void ToKeyPress_APlatformThatReportsNoPhysicalKey_CarriesTheKeyAlone()
	{
		var press = TestKeyEvents.CreateKeyDown(Key.W, physicalKey: PhysicalKey.None).ToKeyPress();

		Assert.IsNotNull(press);
		Assert.AreEqual(KeyCode.W, press.Value.Key);
		Assert.IsNull(press.Value.Position);
	}

	/// <summary>
	/// A dead-character event or an IME event has no key that the model names, so its press keeps the place alone.
	/// Neither Avalonia backend that the package reads raises <see cref="Key.DeadCharProcessed"/>, so this is the reading
	/// of an event that a platform could raise.
	/// </summary>
	[TestMethod]
	[DataRow(Key.DeadCharProcessed)]
	[DataRow(Key.ImeProcessed)]
	public void ToKeyPress_ADeadKeyOrAnImeEvent_CarriesThePlaceAlone(Key key)
	{
		var press = TestKeyEvents.CreateKeyDown(key, physicalKey: PhysicalKey.Backquote).ToKeyPress();

		Assert.IsNotNull(press);
		Assert.IsNull(press.Value.Key);
		Assert.AreEqual(KeyCode.Grave, press.Value.Position);
	}

	[TestMethod]
	public void ToKeyPress_AModifierAlone_IsNull() =>
		Assert.IsNull(TestKeyEvents.CreateKeyDown(Key.LeftCtrl, AvaloniaKeyModifiers.Control, physicalKey: PhysicalKey.ControlLeft).ToKeyPress());

	[TestMethod]
	public void ToKeyPress_NullEvent_Throws()
	{
		KeyEventArgs? args = null;
		Assert.ThrowsExactly<ArgumentNullException>(() => args!.ToKeyPress());
	}

	[TestMethod]
	public void HandleKeyDown_ABindingByPosition_DispatchesOnThePlaceWhateverTheLayoutCallsTheKey()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, _) = CreateDispatcher(CreateService(Position(KeyCode.W)));

		// The cap labeled Z of an AZERTY keyboard sits at the place of W.
		KeyEventArgs args = TestKeyEvents.CreateKeyDown(Key.Z, physicalKey: PhysicalKey.W);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.HandleKeyDown(args, null));
		Assert.AreSequenceEqual([TestCommand.Build], ran);
	}

	[TestMethod]
	public void HandleKeyDown_ADeadKeyBoundByPosition_Dispatches()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, _) = CreateDispatcher(CreateService(Position(KeyCode.Grave)));

		Assert.AreEqual(
			KeyStrokeDispatchOutcome.Dispatched,
			dispatcher.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.DeadCharProcessed, physicalKey: PhysicalKey.Backquote), null)
		);

		Assert.AreSequenceEqual([TestCommand.Build], ran);
	}

	/// <summary>
	/// Avalonia on Windows reports the virtual key of a dead key press as <see cref="KeyEventArgs.Key"/> and raises no
	/// <see cref="Key.DeadCharProcessed"/>, so a binding by character matches a dead key like any other key, as it does
	/// on WPF. The rows are the virtual keys of the French, German and US-International layouts.
	/// </summary>
	[TestMethod]
	[DataRow(Key.Oem6, PhysicalKey.BracketLeft, KeyCode.RightBracket, DisplayName = "French circumflex")]
	[DataRow(Key.Oem5, PhysicalKey.Backquote, KeyCode.Backslash, DisplayName = "German circumflex")]
	[DataRow(Key.Oem6, PhysicalKey.Equal, KeyCode.RightBracket, DisplayName = "German acute")]
	[DataRow(Key.Oem3, PhysicalKey.Backquote, KeyCode.Grave, DisplayName = "US-International grave")]
	[DataRow(Key.Oem7, PhysicalKey.Quote, KeyCode.Apostrophe, DisplayName = "US-International quote")]
	public void HandleKeyDown_ADeadKeyThatWindowsReportsByItsVirtualKey_DispatchesABindingByCharacter(Key key, PhysicalKey physicalKey, KeyCode bound)
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, _) = CreateDispatcher(CreateService(new KeyStroke(bound, KeyModifiers.None)));

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.HandleKeyDown(TestKeyEvents.CreateKeyDown(key, physicalKey: physicalKey), null));
		Assert.AreSequenceEqual([TestCommand.Build], ran);
	}

	/// <summary>
	/// Avalonia on X11 maps no dead keysym to a key, so its lookup falls back to the US QWERTY key of the place: the
	/// press carries that key, which can differ from the key that Windows reports for the layout. The row is the
	/// circumflex of a German layout, whose place is the grave key and whose Windows key is <see cref="Key.Oem5"/>.
	/// </summary>
	[TestMethod]
	public void HandleKeyDown_ADeadKeyThatX11ReportsWithTheKeyOfItsPlace_DispatchesABindingOnThatKey()
	{
		(KeyBindingDispatcher onWindowsKey, List<string> ranOnWindowsKey, _) = CreateDispatcher(CreateService(new KeyStroke(KeyCode.Backslash, KeyModifiers.None)));
		(KeyBindingDispatcher onPlaceKey, List<string> ranOnPlaceKey, _) = CreateDispatcher(CreateService(new KeyStroke(KeyCode.Grave, KeyModifiers.None)));

		KeyEventArgs args = TestKeyEvents.CreateKeyDown(Key.OemTilde, physicalKey: PhysicalKey.Backquote);

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, onWindowsKey.HandleKeyDown(args, null));
		Assert.IsEmpty(ranOnWindowsKey);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, onPlaceKey.HandleKeyDown(args, null));
		Assert.AreSequenceEqual([TestCommand.Build], ranOnPlaceKey);
	}

	/// <summary>
	/// An unmodified key during a composition belongs to the input method, and a position binding must not take letters
	/// out of it.
	/// </summary>
	[TestMethod]
	public void HandleKeyDown_AnImeProcessedPressWithNoModifierOrShiftOnly_IsNotDispatched()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, _) = CreateDispatcher(CreateService(Position(KeyCode.A)));

		Assert.AreEqual(
			KeyStrokeDispatchOutcome.NotHandled,
			dispatcher.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.ImeProcessed, physicalKey: PhysicalKey.A), null)
		);

		Assert.IsEmpty(ran);
	}

	[TestMethod]
	public void HandleKeyDown_AnImeProcessedPressWithAControlModifier_IsDispatched()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, _) = CreateDispatcher(CreateService(Position(KeyCode.A, KeyModifiers.Control)));

		Assert.AreEqual(
			KeyStrokeDispatchOutcome.Dispatched,
			dispatcher.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.ImeProcessed, AvaloniaKeyModifiers.Control, physicalKey: PhysicalKey.A), null)
		);

		Assert.AreSequenceEqual([TestCommand.Build], ran);
	}

	[TestMethod]
	public void HandleKeyDown_AnImeProcessedPressWithShiftOnly_IsNotDispatched()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, _) = CreateDispatcher(CreateService(Position(KeyCode.A, KeyModifiers.Shift)));

		Assert.AreEqual(
			KeyStrokeDispatchOutcome.NotHandled,
			dispatcher.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.ImeProcessed, AvaloniaKeyModifiers.Shift, physicalKey: PhysicalKey.A), null)
		);

		Assert.IsEmpty(ran);
	}

	/// <summary>
	/// The gate keys a held key on the pair of its physical key and its key, so two places that report one key
	/// are held apart.
	/// </summary>
	[TestMethod]
	public void Admit_TwoPlacesThatReportOneKey_AreHeldApart()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			var window = new Window { Content = new TextBox() };

			window.Show();

			using var gate = new KeyRepeatGate(window);

			Assert.IsTrue(gate.Admit(TestKeyEvents.CreateKeyDown(Key.A, physicalKey: PhysicalKey.Q)));
			Assert.IsTrue(gate.Admit(TestKeyEvents.CreateKeyDown(Key.A, physicalKey: PhysicalKey.A)));
			Assert.IsFalse(gate.Admit(TestKeyEvents.CreateKeyDown(Key.A, physicalKey: PhysicalKey.Q)));

			window.Close();
		});
	}

	[TestMethod]
	public void HandleKeyDown_TheRepeatOfAConsumedPressByPosition_ReportsTheOutcomeOfThePressAndRunsNothing()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			var window = new Window { Content = new TextBox() };

			window.Show();

			using var gate = new KeyRepeatGate(window);

			(KeyBindingDispatcher dispatcher, List<string> ran, _) = CreateDispatcher(CreateService(Position(KeyCode.W)));

			Assert.AreEqual(
				KeyStrokeDispatchOutcome.Dispatched,
				dispatcher.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.Z, physicalKey: PhysicalKey.W), null, gate)
			);

			Assert.AreEqual(
				KeyStrokeDispatchOutcome.Dispatched,
				dispatcher.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.Z, physicalKey: PhysicalKey.W), null, gate)
			);

			Assert.AreSequenceEqual([TestCommand.Build], ran);

			window.Close();
		});
	}

	[TestMethod]
	public void Record_APositionKind_RecordsThePositionAndMarksTheEventHandled()
	{
		var recorder = new KeyChordRecorder { StrokeKind = KeyStrokeKind.Position };
		KeyEventArgs e = TestKeyEvents.CreateKeyDown(Key.Z, AvaloniaKeyModifiers.Control, physicalKey: PhysicalKey.W);

		Assert.AreEqual(KeyChordRecordOutcome.Recorded, recorder.Record(e));
		Assert.AreEqual(new KeyChord(Position(KeyCode.W, KeyModifiers.Control)), recorder.Draft);
		Assert.IsTrue(e.Handled);
	}

	[TestMethod]
	public void Record_TheCharacterKind_RecordsTheKeyOfTheLayout()
	{
		var recorder = new KeyChordRecorder();

		recorder.Record(TestKeyEvents.CreateKeyDown(Key.Z, AvaloniaKeyModifiers.Control, physicalKey: PhysicalKey.W));

		Assert.AreEqual(new KeyChord(new KeyStroke(KeyCode.Z, KeyModifiers.Control)), recorder.Draft);
	}

	[TestMethod]
	public void Record_APositionKindAndAKeyWithNoPlace_RecordsTheStrokeByCharacter()
	{
		var recorder = new KeyChordRecorder { StrokeKind = KeyStrokeKind.Position };

		recorder.Record(TestKeyEvents.CreateKeyDown(Key.F5, physicalKey: PhysicalKey.F5));

		Assert.AreEqual(new KeyChord(new KeyStroke(KeyCode.F5, KeyModifiers.None)), recorder.Draft);
	}

	[TestMethod]
	public void Record_AnImeProcessedPress_IsIgnoredButStillMarkedHandled()
	{
		var recorder = new KeyChordRecorder { StrokeKind = KeyStrokeKind.Position };
		KeyEventArgs e = TestKeyEvents.CreateKeyDown(Key.ImeProcessed, physicalKey: PhysicalKey.A);

		Assert.AreEqual(KeyChordRecordOutcome.Ignored, recorder.Record(e));
		Assert.IsFalse(recorder.Draft.IsInitialized);
		Assert.IsTrue(e.Handled);
	}

	[TestMethod]
	public void Record_AModifierOnlyPress_ShowsTheHeldModifiers()
	{
		var recorder = new KeyChordRecorder();

		Assert.AreEqual(
			KeyChordRecordOutcome.Ignored,
			recorder.Record(TestKeyEvents.CreateKeyDown(Key.LeftCtrl, AvaloniaKeyModifiers.Control, physicalKey: PhysicalKey.ControlLeft))
		);

		Assert.AreEqual(KeyModifiers.Control, recorder.HeldModifiers);
	}

	[TestMethod]
	public void Record_PlainTab_PassesOnAndLeavesTheEventUnhandledSoTheFocusCanMove()
	{
		var recorder = new KeyChordRecorder();
		KeyEventArgs e = TestKeyEvents.CreateKeyDown(Key.Tab, physicalKey: PhysicalKey.Tab);

		Assert.AreEqual(KeyChordRecordOutcome.PassedOn, recorder.Record(e));
		Assert.IsFalse(e.Handled);
		Assert.IsFalse(recorder.Draft.IsInitialized);
	}

	[TestMethod]
	public void Record_ShiftTab_PassesOnAndLeavesTheEventUnhandled()
	{
		var recorder = new KeyChordRecorder();
		KeyEventArgs e = TestKeyEvents.CreateKeyDown(Key.Tab, AvaloniaKeyModifiers.Shift, physicalKey: PhysicalKey.Tab);

		Assert.AreEqual(KeyChordRecordOutcome.PassedOn, recorder.Record(e));
		Assert.IsFalse(e.Handled);
	}

	[TestMethod]
	[DataRow(AvaloniaKeyModifiers.Control, KeyModifiers.Control)]
	[DataRow(AvaloniaKeyModifiers.Alt, KeyModifiers.Alt)]
	[DataRow(AvaloniaKeyModifiers.Meta, KeyModifiers.Meta)]
	public void Record_TabWithControlAltOrWindows_RecordsTheStrokeAndMarksTheEventHandled(AvaloniaKeyModifiers held, KeyModifiers expected)
	{
		var recorder = new KeyChordRecorder();
		KeyEventArgs e = TestKeyEvents.CreateKeyDown(Key.Tab, held, physicalKey: PhysicalKey.Tab);

		Assert.AreEqual(KeyChordRecordOutcome.Recorded, recorder.Record(e));
		Assert.AreEqual(new KeyChord(new KeyStroke(KeyCode.Tab, expected)), recorder.Draft);
		Assert.IsTrue(e.Handled);
	}

	[TestMethod]
	public void Record_PlainTabWhileTheHostRecordsIt_RecordsTheStrokeAndMarksTheEventHandled()
	{
		var recorder = new KeyChordRecorder { RecordPlainTab = true };
		KeyEventArgs e = TestKeyEvents.CreateKeyDown(Key.Tab, physicalKey: PhysicalKey.Tab);

		Assert.AreEqual(KeyChordRecordOutcome.Recorded, recorder.Record(e));
		Assert.AreEqual(new KeyChord(new KeyStroke(KeyCode.Tab, KeyModifiers.None)), recorder.Draft);
		Assert.IsTrue(e.Handled);
	}

	[TestMethod]
	public void Record_NullArguments_Throw()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => KeyChordRecorderExtensions.Record(null!, TestKeyEvents.CreateKeyDown(Key.S)));
		Assert.ThrowsExactly<ArgumentNullException>(() => new KeyChordRecorder().Record(null!));
	}
}
