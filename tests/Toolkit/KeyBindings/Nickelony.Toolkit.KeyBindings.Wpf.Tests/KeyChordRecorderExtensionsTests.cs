using System.Windows.Input;

namespace Nickelony.Toolkit.KeyBindings.Wpf.Tests;

[STATestClass]
public sealed class KeyChordRecorderExtensionsTests
{
	[TestMethod]
	public void Record_AKeyDownWithModifiers_RecordsTheStrokeAndMarksTheEventHandled()
	{
		var recorder = new KeyChordRecorder();
		KeyEventArgs e = TestKeyEvents.CreateKeyDown(Key.S, Key.LeftCtrl, Key.LeftShift);

		KeyChordRecordOutcome outcome = recorder.Record(e);

		Assert.AreEqual(KeyChordRecordOutcome.Recorded, outcome);
		Assert.AreEqual(new KeyChord(new KeyStroke(KeyCode.S, KeyModifiers.Control | KeyModifiers.Shift)), recorder.Draft);
		Assert.IsTrue(e.Handled);
	}

	[TestMethod]
	public void Record_AModifierOnlyKeyDown_ShowsTheHeldModifiersAndStillSwallowsTheKey()
	{
		var recorder = new KeyChordRecorder();
		KeyEventArgs e = TestKeyEvents.CreateKeyDown(Key.LeftCtrl);

		KeyChordRecordOutcome outcome = recorder.Record(e);

		Assert.AreEqual(KeyChordRecordOutcome.Ignored, outcome);
		Assert.AreEqual(KeyModifiers.Control, recorder.HeldModifiers);
		Assert.IsTrue(e.Handled);
	}

	[TestMethod]
	public void Record_EscapeAlone_Cancels()
	{
		var recorder = new KeyChordRecorder();
		recorder.Record(TestKeyEvents.CreateKeyDown(Key.K, Key.LeftCtrl));

		Assert.AreEqual(KeyChordRecordOutcome.Canceled, recorder.Record(TestKeyEvents.CreateKeyDown(Key.Escape)));
		Assert.IsFalse(recorder.Draft.IsInitialized);
	}

	[TestMethod]
	public void Record_PlainTab_PassesOnAndLeavesTheEventUnhandledSoTheFocusCanMove()
	{
		var recorder = new KeyChordRecorder();
		KeyEventArgs e = TestKeyEvents.CreateKeyDown(Key.Tab);

		Assert.AreEqual(KeyChordRecordOutcome.PassedOn, recorder.Record(e));
		Assert.IsFalse(e.Handled);
		Assert.IsFalse(recorder.Draft.IsInitialized);
	}

	[TestMethod]
	public void Record_ShiftTab_PassesOnAndLeavesTheEventUnhandled()
	{
		var recorder = new KeyChordRecorder();
		KeyEventArgs e = TestKeyEvents.CreateKeyDown(Key.Tab, Key.LeftShift);

		Assert.AreEqual(KeyChordRecordOutcome.PassedOn, recorder.Record(e));
		Assert.IsFalse(e.Handled);
	}

	[TestMethod]
	public void Record_ControlTab_RecordsTheStrokeAndMarksTheEventHandled()
	{
		var recorder = new KeyChordRecorder();
		KeyEventArgs e = TestKeyEvents.CreateKeyDown(Key.Tab, Key.LeftCtrl);

		Assert.AreEqual(KeyChordRecordOutcome.Recorded, recorder.Record(e));
		Assert.AreEqual(new KeyChord(new KeyStroke(KeyCode.Tab, KeyModifiers.Control)), recorder.Draft);
		Assert.IsTrue(e.Handled);
	}

	[TestMethod]
	public void Record_WindowsTab_RecordsTheStrokeAndMarksTheEventHandled()
	{
		var recorder = new KeyChordRecorder();
		KeyEventArgs e = TestKeyEvents.CreateKeyDown(Key.Tab, Key.LWin);

		Assert.AreEqual(KeyChordRecordOutcome.Recorded, recorder.Record(e));
		Assert.AreEqual(new KeyChord(new KeyStroke(KeyCode.Tab, KeyModifiers.Meta)), recorder.Draft);
		Assert.IsTrue(e.Handled);
	}

	[TestMethod]
	public void Record_PlainTabWhileTheHostRecordsIt_RecordsTheStrokeAndMarksTheEventHandled()
	{
		var recorder = new KeyChordRecorder { RecordsPlainTab = true };
		KeyEventArgs e = TestKeyEvents.CreateKeyDown(Key.Tab);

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
