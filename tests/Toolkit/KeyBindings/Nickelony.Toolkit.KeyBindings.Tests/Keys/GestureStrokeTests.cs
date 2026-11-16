using Nickelony.Toolkit.KeyBindings.OverrideEntries;
using Nickelony.Toolkit.KeyBindings.Testing;
using static Nickelony.Toolkit.KeyBindings.Testing.KeyBindingTestHelpers;
using static Nickelony.Toolkit.KeyBindings.Tests.WarningLogTestHelpers;

namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Pins the gestures of the key model: a press of a mouse button and the double tap of a modifier, as strokes,
/// chords and persisted text.
/// </summary>
[TestClass]
public sealed class GestureStrokeTests
{
	private static readonly KeyCode[] s_gestures =
	[
		KeyCode.MouseLeft,
		KeyCode.MouseMiddle,
		KeyCode.MouseRight,
		KeyCode.MouseBack,
		KeyCode.MouseForward,
		KeyCode.MouseLeftDouble,
		KeyCode.ShiftDoubleTap,
		KeyCode.ControlDoubleTap,
		KeyCode.AltDoubleTap,
		KeyCode.MetaDoubleTap,
	];

	[TestMethod]
	public void IsGesture_IsTrueForEveryMouseButtonAndDoubleTapAndFalseForAKey()
	{
		foreach (KeyCode key in s_gestures)
			Assert.IsTrue(new KeyStroke(key, KeyModifiers.None).IsGesture, key.ToString());

		Assert.IsFalse(new KeyStroke(KeyCode.IntlBackslash, KeyModifiers.None).IsGesture);
		Assert.IsFalse(new KeyStroke(KeyCode.S, KeyModifiers.Control).IsGesture);
		Assert.IsFalse(default(KeyStroke).IsGesture);
	}

	[TestMethod]
	public void AMouseButton_TakesModifiers_SoAClickCanBeModified()
	{
		var stroke = new KeyStroke(KeyCode.MouseLeft, KeyModifiers.Control | KeyModifiers.Alt);

		Assert.AreEqual("Control+Alt+MouseLeft", stroke.ToString());
		Assert.IsTrue(KeyStroke.TryParse("ctrl+alt+mouseleft", out KeyStroke parsed));
		Assert.AreEqual(stroke, parsed);
	}

	[TestMethod]
	public void TheDoubleTapOfAModifier_TakesNoModifiers()
	{
		Assert.ThrowsExactly<ArgumentException>(() => new KeyStroke(KeyCode.ShiftDoubleTap, KeyModifiers.Control));
		Assert.IsFalse(KeyStroke.TryParse("Control+ShiftDoubleTap", out _));
		Assert.IsTrue(KeyStroke.TryParse("ShiftDoubleTap", out KeyStroke parsed));
		Assert.AreEqual(new KeyStroke(KeyCode.ShiftDoubleTap, KeyModifiers.None), parsed);
	}

	[TestMethod]
	public void AGestureBesideAnotherStroke_IsNoChord()
	{
		var click = new KeyStroke(KeyCode.MouseLeft, KeyModifiers.Control);
		var key = new KeyStroke(KeyCode.K, KeyModifiers.Control);

		Assert.ThrowsExactly<ArgumentException>(() => new KeyChord(key, click));
		Assert.ThrowsExactly<ArgumentException>(() => new KeyChord(click, key));
		Assert.ThrowsExactly<ArgumentException>(() => new KeyChord(click, click));

		Assert.IsFalse(KeyChord.TryParse("Control+K, Control+MouseLeft", out _));
		Assert.IsFalse(KeyChord.TryParse("Control+MouseLeft Control+K", out _));
		Assert.IsFalse(KeyChord.TryParse("ShiftDoubleTap, ShiftDoubleTap", out _));
	}

	[TestMethod]
	public void AGesture_IsAChordOfOneStroke_AndConvertsToOne()
	{
		KeyChord chord = new KeyStroke(KeyCode.MouseMiddle, KeyModifiers.None);

		Assert.AreEqual(1, chord.StrokeCount);
		Assert.IsTrue(KeyChord.TryParse("MouseMiddle", out KeyChord parsed));
		Assert.AreEqual(chord, parsed);
	}

	[TestMethod]
	[DataRow("Windows", KeyCode.MouseLeft, KeyModifiers.Control, "Ctrl+Click")]
	[DataRow("Windows", KeyCode.MouseMiddle, KeyModifiers.None, "Middle Click")]
	[DataRow("Windows", KeyCode.MouseLeftDouble, KeyModifiers.Alt, "Alt+Double Click")]
	[DataRow("Windows", KeyCode.MouseBack, KeyModifiers.None, "Back Button")]
	[DataRow("Windows", KeyCode.ShiftDoubleTap, KeyModifiers.None, "Double Shift")]
	[DataRow("Windows", KeyCode.MetaDoubleTap, KeyModifiers.None, "Double Win")]
	[DataRow("Linux", KeyCode.MetaDoubleTap, KeyModifiers.None, "Double Super")]
	[DataRow("MacOS", KeyCode.ShiftDoubleTap, KeyModifiers.None, "⇧⇧")]
	[DataRow("MacOS", KeyCode.MetaDoubleTap, KeyModifiers.None, "⌘⌘")]
	[DataRow("MacOS", KeyCode.MouseLeft, KeyModifiers.Meta, "⌘Click")]
	[DataRow("Default", KeyCode.MouseRight, KeyModifiers.Shift, "Shift+MouseRight")]
	public void TheDisplayText_NamesTheGestureAsThePlatformDoes_AndReadsBack(string preset, KeyCode key, KeyModifiers modifiers, string expected)
	{
		KeyDisplayProfile profile = preset switch
		{
			"Windows" => KeyDisplayProfile.Windows,
			"Linux" => KeyDisplayProfile.Linux,
			"MacOS" => KeyDisplayProfile.MacOS,
			_ => KeyDisplayProfile.Default,
		};

		var stroke = new KeyStroke(key, modifiers);
		string text = new DesktopKeyDisplayTextFormatter(profile).GetDisplayText(stroke);

		Assert.AreEqual(expected, text);
		Assert.IsTrue(profile.CreateParser().TryParseStroke(text, out KeyStroke parsed), text);
		Assert.AreEqual(stroke, parsed);
	}

	[TestMethod]
	public void AGestureOverride_RoundTripsThroughTheCodec()
	{
		foreach (KeyCode key in s_gestures)
		{
			KeyModifiers modifiers = key is >= KeyCode.ShiftDoubleTap ? KeyModifiers.None : KeyModifiers.Control | KeyModifiers.Shift;
			var chord = new KeyChord(new KeyStroke(key, modifiers));

			KeyBindingOverrideChord binding = KeyBindingOverrideCodec.CreateBinding(chord);
			KeyChord? parsed = new KeyBindingOverrideCodec(new RecordingLogger()).ParseBinding(binding, "Open", logDiagnostics: false);

			Assert.AreEqual(chord, parsed, key.ToString());
		}
	}

	[TestMethod]
	public void AStoredSequenceThatHoldsAGesture_IsSkippedWithAWarning()
	{
		var logger = new RecordingLogger();

		KeyBindingOverrides overrides = CreateChordOverrides("Save", [("K", (int)KeyModifiers.Control), ("MouseLeft", (int)KeyModifiers.Control)]);
		KeyBindingService service = CreateService(overrides, logger: logger);

		AssertSingleWarning(logger, 4007, "Save");
		Assert.AreEqual(new KeyStroke(KeyCode.S, KeyModifiers.Control), service.GetBindings(TestCommand.Save).Single());
	}

	[TestMethod]
	public void AStoredDoubleTapWithAModifier_IsSkippedWithAWarning()
	{
		var logger = new RecordingLogger();

		KeyBindingOverrides overrides = CreateOverrides("Save", ("ShiftDoubleTap", (int)KeyModifiers.Control));
		KeyBindingService service = CreateService(overrides, logger: logger);

		AssertSingleWarning(logger, 4007, "Save");

		Assert.AreEqual(
			new KeyStroke(KeyCode.S, KeyModifiers.Control),
			service.GetBindings(TestCommand.Save).Single(),
			"The defaults stand, as for any invalid override."
		);
	}
}
