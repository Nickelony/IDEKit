namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Covers the recorder of a "define keybinding" box: what it ignores, what it records, how Escape cancels
/// and the live modifiers.
/// </summary>
[TestClass]
public sealed class KeyChordRecorderTests
{
	private static readonly KeyStroke s_controlK = new(KeyCode.K, KeyModifiers.Control);
	private static readonly KeyStroke s_s = new(KeyCode.S, KeyModifiers.None);

	[TestMethod]
	public void Record_TwoStrokes_BuildsTheDraftChordInOrder()
	{
		var recorder = new KeyChordRecorder();

		Assert.AreEqual(KeyChordRecordOutcome.Recorded, recorder.Record(s_controlK, KeyModifiers.Control));
		Assert.AreEqual(KeyChordRecordOutcome.Recorded, recorder.Record(s_s, KeyModifiers.None));

		Assert.AreEqual(new KeyChord(s_controlK, s_s), recorder.Draft);
		Assert.AreEqual("Control+K, S", recorder.Draft.ToString());
	}

	[TestMethod]
	public void Record_AModifierOnlyPress_IsIgnoredButShowsTheHeldModifiers()
	{
		var recorder = new KeyChordRecorder();

		KeyChordRecordOutcome outcome = recorder.Record(press: null, KeyModifiers.Control | KeyModifiers.Shift);

		Assert.AreEqual(KeyChordRecordOutcome.Ignored, outcome);
		Assert.AreEqual(KeyModifiers.Control | KeyModifiers.Shift, recorder.HeldModifiers);
		Assert.IsFalse(recorder.Draft.IsInitialized);
	}

	[TestMethod]
	public void Record_AnAutoRepeat_IsIgnoredAndRecordsNothing()
	{
		var recorder = new KeyChordRecorder();
		recorder.Record(s_controlK, KeyModifiers.Control);

		Assert.AreEqual(KeyChordRecordOutcome.Ignored, recorder.Record(s_controlK, KeyModifiers.Control, isRepeat: true));
		Assert.AreEqual(1, recorder.Draft.StrokeCount);
	}

	[TestMethod]
	public void Record_EscapeAlone_DiscardsTheDraftAndCancels()
	{
		var recorder = new KeyChordRecorder();
		recorder.Record(s_controlK, KeyModifiers.Control);

		KeyChordRecordOutcome outcome = recorder.Record(new KeyStroke(KeyCode.Escape, KeyModifiers.None), KeyModifiers.None);

		Assert.AreEqual(KeyChordRecordOutcome.Canceled, outcome);
		Assert.IsFalse(recorder.Draft.IsInitialized);
		Assert.AreEqual(KeyModifiers.None, recorder.HeldModifiers);
	}

	[TestMethod]
	public void Record_EscapeWithAModifier_IsAStrokeLikeAnyOther()
	{
		var recorder = new KeyChordRecorder();
		var shiftEscape = new KeyStroke(KeyCode.Escape, KeyModifiers.Shift);

		Assert.AreEqual(KeyChordRecordOutcome.Recorded, recorder.Record(shiftEscape, KeyModifiers.Shift));
		Assert.AreEqual(new KeyChord(shiftEscape), recorder.Draft);
	}

	[TestMethod]
	public void Record_AFullDraft_IgnoresFurtherStrokesUntilTheHostResets()
	{
		var recorder = new KeyChordRecorder();

		for (int index = 0; index < KeyChord.MaxStrokeCount; index++)
			Assert.AreEqual(KeyChordRecordOutcome.Recorded, recorder.Record(s_s, KeyModifiers.None));

		Assert.AreEqual(KeyChordRecordOutcome.Ignored, recorder.Record(s_s, KeyModifiers.None));
		Assert.AreEqual(KeyChord.MaxStrokeCount, recorder.Draft.StrokeCount);

		recorder.Reset();

		Assert.AreEqual(KeyChordRecordOutcome.Recorded, recorder.Record(s_s, KeyModifiers.None));
		Assert.AreEqual(1, recorder.Draft.StrokeCount);
	}

	[TestMethod]
	public void Record_AnUninitializedStroke_IsIgnored()
	{
		var recorder = new KeyChordRecorder();
		Assert.AreEqual(KeyChordRecordOutcome.Ignored, recorder.Record(default(KeyStroke), KeyModifiers.None));
	}

	[TestMethod]
	[DataRow(KeyModifiers.None)]
	[DataRow(KeyModifiers.Shift)]
	public void Record_TabWithoutAModifierOrWithShift_PassesOnAndKeepsTheDraft(KeyModifiers modifiers)
	{
		var recorder = new KeyChordRecorder();

		recorder.Record(s_controlK, KeyModifiers.Control);

		Assert.AreEqual(KeyChordRecordOutcome.PassedOn, recorder.Record(new KeyStroke(KeyCode.Tab, modifiers), modifiers));
		Assert.AreEqual(new KeyChord(s_controlK), recorder.Draft);
	}

	[TestMethod]
	public void Record_ARepeatOfPlainTab_PassesOn()
	{
		var recorder = new KeyChordRecorder();

		Assert.AreEqual(
			KeyChordRecordOutcome.PassedOn,
			recorder.Record(new KeyStroke(KeyCode.Tab, KeyModifiers.None), KeyModifiers.None, isRepeat: true)
		);
	}

	[TestMethod]
	[DataRow(KeyModifiers.Control)]
	[DataRow(KeyModifiers.Alt)]
	[DataRow(KeyModifiers.Meta)]
	[DataRow(KeyModifiers.Control | KeyModifiers.Shift)]
	public void Record_TabWithControlAltOrMeta_RecordsTheStroke(KeyModifiers modifiers)
	{
		var recorder = new KeyChordRecorder();
		var stroke = new KeyStroke(KeyCode.Tab, modifiers);

		Assert.AreEqual(KeyChordRecordOutcome.Recorded, recorder.Record(stroke, modifiers));
		Assert.AreEqual(new KeyChord(stroke), recorder.Draft);
	}

	[TestMethod]
	[DataRow(KeyModifiers.None)]
	[DataRow(KeyModifiers.Shift)]
	public void Record_PlainTabWhileTheHostRecordsIt_RecordsTheStroke(KeyModifiers modifiers)
	{
		var recorder = new KeyChordRecorder { RecordsPlainTab = true };
		var stroke = new KeyStroke(KeyCode.Tab, modifiers);

		Assert.AreEqual(KeyChordRecordOutcome.Recorded, recorder.Record(stroke, modifiers));
		Assert.AreEqual(new KeyChord(stroke), recorder.Draft);
	}

	[TestMethod]
	public void RecordsPlainTab_ByDefault_IsOff() => Assert.IsFalse(new KeyChordRecorder().RecordsPlainTab);

	[TestMethod]
	public void Record_APositionKindAndPlainTab_PassesOnBecauseTabHasNoPlace()
	{
		var recorder = new KeyChordRecorder { StrokeKind = KeyStrokeKind.Position };
		var press = new KeyPress(KeyCode.Tab, position: null, KeyModifiers.None);

		Assert.AreEqual(KeyChordRecordOutcome.PassedOn, recorder.Record(press, KeyModifiers.None));
	}

	[TestMethod]
	[DataRow(KeyChordRecordOutcome.Unknown, 0)]
	[DataRow(KeyChordRecordOutcome.Ignored, 1)]
	[DataRow(KeyChordRecordOutcome.Recorded, 2)]
	[DataRow(KeyChordRecordOutcome.Canceled, 3)]
	[DataRow(KeyChordRecordOutcome.PassedOn, 4)]
	public void KeyChordRecordOutcome_Member_KeepsItsValue(KeyChordRecordOutcome outcome, int value)
	{
		Assert.AreEqual(value, (int)outcome);
		Assert.HasCount(5, Enum.GetValues<KeyChordRecordOutcome>());
	}
}
