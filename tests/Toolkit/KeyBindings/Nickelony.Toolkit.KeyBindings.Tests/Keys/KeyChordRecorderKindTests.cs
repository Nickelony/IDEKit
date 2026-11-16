namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Covers the reading of a press that the recorder keeps, which its <see cref="KeyChordRecorder.StrokeKind"/> chooses.
/// </summary>
[TestClass]
public sealed class KeyChordRecorderKindTests
{
	private static KeyStroke Position(KeyCode key, KeyModifiers modifiers = KeyModifiers.None) => new(key, modifiers, KeyStrokeKind.Position);

	[TestMethod]
	public void StrokeKind_ByDefault_IsCharacter() => Assert.AreEqual(KeyStrokeKind.Character, new KeyChordRecorder().StrokeKind);

	[TestMethod]
	public void Record_TheCharacterKind_RecordsTheKeyOfTheLayout()
	{
		var recorder = new KeyChordRecorder();
		var press = new KeyPress(KeyCode.Z, KeyCode.W, KeyModifiers.Control);

		Assert.AreEqual(KeyChordRecordOutcome.Recorded, recorder.Record(press, KeyModifiers.Control));
		Assert.AreEqual(new KeyChord(new KeyStroke(KeyCode.Z, KeyModifiers.Control)), recorder.Draft);
	}

	[TestMethod]
	public void Record_ThePositionKind_RecordsThePlaceOfTheKey()
	{
		var recorder = new KeyChordRecorder { StrokeKind = KeyStrokeKind.Position };
		var press = new KeyPress(KeyCode.Z, KeyCode.W, KeyModifiers.Control);

		Assert.AreEqual(KeyChordRecordOutcome.Recorded, recorder.Record(press, KeyModifiers.Control));
		Assert.AreEqual(new KeyChord(Position(KeyCode.W, KeyModifiers.Control)), recorder.Draft);
	}

	/// <summary>
	/// A press whose key has no position, such as F5, has one reading, so the kind that the user asked for falls
	/// back to it.
	/// </summary>
	[TestMethod]
	public void Record_ThePositionKindAndAKeyWithNoPlace_RecordsTheStrokeByCharacter()
	{
		var recorder = new KeyChordRecorder { StrokeKind = KeyStrokeKind.Position };
		var press = new KeyPress(KeyCode.F5, position: null, KeyModifiers.None);

		Assert.AreEqual(KeyChordRecordOutcome.Recorded, recorder.Record(press, KeyModifiers.None));
		Assert.AreEqual(new KeyChord(new KeyStroke(KeyCode.F5, KeyModifiers.None)), recorder.Draft);
	}

	[TestMethod]
	public void Record_ThePositionKindAndAKeyWithNoCharacterReading_RecordsThePlace()
	{
		var recorder = new KeyChordRecorder { StrokeKind = KeyStrokeKind.Position };
		var deadKey = new KeyPress(key: null, KeyCode.Grave, KeyModifiers.None);

		Assert.AreEqual(KeyChordRecordOutcome.Recorded, recorder.Record(deadKey, KeyModifiers.None));
		Assert.AreEqual(new KeyChord(Position(KeyCode.Grave)), recorder.Draft);
	}

	[TestMethod]
	public void Record_TheCharacterKindAndAKeyWithNoCharacterReading_IsIgnored()
	{
		var recorder = new KeyChordRecorder();
		var deadKey = new KeyPress(key: null, KeyCode.Grave, KeyModifiers.None);

		Assert.AreEqual(KeyChordRecordOutcome.Ignored, recorder.Record(deadKey, KeyModifiers.None));
		Assert.IsFalse(recorder.Draft.IsInitialized);
	}

	[TestMethod]
	public void Record_ThePositionKindAndEscapeAlone_Cancels()
	{
		var recorder = new KeyChordRecorder { StrokeKind = KeyStrokeKind.Position };

		recorder.Record(new KeyPress(KeyCode.K, KeyCode.K, KeyModifiers.Control), KeyModifiers.Control);

		Assert.AreEqual(
			KeyChordRecordOutcome.Canceled,
			recorder.Record(new KeyPress(KeyCode.Escape, position: null, KeyModifiers.None), KeyModifiers.None)
		);

		Assert.IsFalse(recorder.Draft.IsInitialized);
	}

	[TestMethod]
	public void Record_AStrokeThatConvertsToAPress_IsRecordedAsBefore()
	{
		var recorder = new KeyChordRecorder();
		var stroke = new KeyStroke(KeyCode.S, KeyModifiers.Control);

		Assert.AreEqual(KeyChordRecordOutcome.Recorded, recorder.Record(stroke, KeyModifiers.Control));
		Assert.AreEqual(new KeyChord(stroke), recorder.Draft);
	}

	[TestMethod]
	public void Record_AChordOfBothKinds_KeepsEachStrokeAsTheKindOfItsMoment()
	{
		var recorder = new KeyChordRecorder();

		recorder.Record(new KeyPress(KeyCode.K, KeyCode.K, KeyModifiers.Control), KeyModifiers.Control);

		recorder.StrokeKind = KeyStrokeKind.Position;
		recorder.Record(new KeyPress(KeyCode.Z, KeyCode.W, KeyModifiers.None), KeyModifiers.None);

		Assert.AreEqual("Control+K, [W]", recorder.Draft.ToString());
	}

	[TestMethod]
	public void StrokeKind_AnUndefinedValue_Throws()
	{
		var recorder = new KeyChordRecorder();

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => recorder.StrokeKind = (KeyStrokeKind)9);
		Assert.AreEqual(KeyStrokeKind.Character, recorder.StrokeKind);
	}
}
