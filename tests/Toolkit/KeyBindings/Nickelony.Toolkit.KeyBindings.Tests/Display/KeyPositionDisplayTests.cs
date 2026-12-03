using Nickelony.Toolkit.KeyBindings.Testing;

namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Covers what a formatter shows for a stroke by position and for a punctuation key of a stroke by character
/// under a keyboard layout.
/// </summary>
[TestClass]
public sealed class KeyPositionDisplayTests
{
	private static readonly DesktopKeyDisplayTextFormatter s_windows = new(KeyDisplayProfile.Windows);

	private static KeyStroke Position(KeyCode key, KeyModifiers modifiers = KeyModifiers.Control) => new(key, modifiers, KeyStrokeKind.Position);

	private static KeyStroke Character(KeyCode key, KeyModifiers modifiers = KeyModifiers.Control) => new(key, modifiers);

	/// <summary>
	/// A stroke by position shows what its key shows, so a menu item names the key to press and not a place the user
	/// must translate.
	/// </summary>
	[TestMethod]
	public void GetDisplayText_AStrokeByPosition_ShowsTheStrokeByCharacterOfTheKeyTheLayoutGivesThePlace()
	{
		Assert.AreEqual("Ctrl+Z", s_windows.GetDisplayText(Position(KeyCode.W), TestKeyLayouts.Azerty));
		Assert.AreEqual("Ctrl+W", s_windows.GetDisplayText(Position(KeyCode.W), TestKeyLayouts.Qwertz));
		Assert.AreEqual("Ctrl+Y", s_windows.GetDisplayText(Position(KeyCode.Z), TestKeyLayouts.Qwertz));
		Assert.AreEqual("Control+Z", KeyDisplayTextFormatter.Default.GetDisplayText(Position(KeyCode.W), TestKeyLayouts.Azerty));
	}

	[TestMethod]
	public void GetDisplayText_AMainRowDigitByPosition_ShowsItsKeyNameUnderEveryLayout()
	{
		var digitOne = new KeyLayout(
			new Dictionary<KeyCode, KeyCode> { [KeyCode.D1] = KeyCode.D1 },
			new Dictionary<KeyCode, string> { [KeyCode.D1] = "&" }
		);

		Assert.AreEqual("Ctrl+1", s_windows.GetDisplayText(Position(KeyCode.D1), digitOne), "The cap that carries & is not named.");
		Assert.AreEqual("Ctrl+1", s_windows.GetDisplayText(Character(KeyCode.D1), digitOne));
		Assert.AreEqual("Ctrl+1", s_windows.GetDisplayText(Position(KeyCode.D1), TestKeyLayouts.Azerty));
	}

	[TestMethod]
	public void GetDisplayText_AStrokeByPositionWithNoLayout_ShowsTheCanonicalText()
	{
		Assert.AreEqual("Control+[W]", KeyDisplayTextFormatter.Default.GetDisplayText(Position(KeyCode.W)));
		Assert.AreEqual("Ctrl+[W]", s_windows.GetDisplayText(Position(KeyCode.W), layout: null));
		Assert.AreEqual("[1]", KeyDisplayTextFormatter.Default.GetDisplayText(Position(KeyCode.D1, KeyModifiers.None)));
	}

	[TestMethod]
	public void GetDisplayText_AStrokeByPositionAtAPlaceTheLayoutDoesNotKnow_ShowsTheCanonicalText()
	{
		var layout = new KeyLayout(new Dictionary<KeyCode, KeyCode>(), new Dictionary<KeyCode, string>());
		Assert.AreEqual("Ctrl+[LeftBracket]", s_windows.GetDisplayText(Position(KeyCode.LeftBracket), layout));
	}

	/// <summary>
	/// The label of the cap wins over the glyph of the profile: Alt+Backslash is the key labeled ^ on a German layout.
	/// </summary>
	[TestMethod]
	public void GetDisplayText_ACharacterStrokeOfAPunctuationKey_ShowsTheLabelOfItsCap()
	{
		Assert.AreEqual("Alt+^", s_windows.GetDisplayText(Character(KeyCode.Backslash, KeyModifiers.Alt), TestKeyLayouts.German));
		Assert.AreEqual("Ctrl+#", s_windows.GetDisplayText(Character(KeyCode.Slash), TestKeyLayouts.German));
	}

	[TestMethod]
	public void GetDisplayText_APositionAtAPunctuationPlace_ShowsTheLabelOfTheCapOfItsKey()
	{
		Assert.AreEqual("Ctrl+#", s_windows.GetDisplayText(Position(KeyCode.Backslash), TestKeyLayouts.German));
		Assert.AreEqual("Ctrl+^", s_windows.GetDisplayText(Position(KeyCode.Grave), TestKeyLayouts.German));
	}

	[TestMethod]
	public void GetDisplayText_ALayoutWithNoLabelForTheKey_LeavesTheTextOfTheProfile()
	{
		Assert.AreEqual("Alt+\\", s_windows.GetDisplayText(Character(KeyCode.Backslash, KeyModifiers.Alt), TestKeyLayouts.Qwerty));
		Assert.AreEqual("Alt+\\", s_windows.GetDisplayText(Character(KeyCode.Backslash, KeyModifiers.Alt), layout: null));
	}

	[TestMethod]
	public void GetDisplayText_ALabelOfTheLayout_NeverRelabelsALetterOrADigit()
	{
		var layout = new KeyLayout(new Dictionary<KeyCode, KeyCode>(), new Dictionary<KeyCode, string> { [KeyCode.A] = "ф", [KeyCode.D1] = "!" });

		Assert.AreEqual("Ctrl+A", s_windows.GetDisplayText(Character(KeyCode.A), layout));
		Assert.AreEqual("Ctrl+1", s_windows.GetDisplayText(Character(KeyCode.D1), layout));
	}

	[TestMethod]
	public void GetDisplayText_AHostLabelOverride_WinsOverTheLabelOfTheLayout()
	{
		var formatter = new DesktopKeyDisplayTextFormatter(
			KeyDisplayProfile.Windows with
			{
				GetKeyLabelOverride = key => key == KeyCode.Backslash ? "Hat" : null,
			}
		);

		Assert.AreEqual("Alt+Hat", formatter.GetDisplayText(Character(KeyCode.Backslash, KeyModifiers.Alt), TestKeyLayouts.German));
		Assert.AreEqual("Alt+#", formatter.GetDisplayText(Character(KeyCode.Slash, KeyModifiers.Alt), TestKeyLayouts.German));
	}

	/// <summary>
	/// The canonical formatter shows key names and never labels, so its text for a stroke by character still parses
	/// back to it.
	/// </summary>
	[TestMethod]
	public void GetDisplayText_TheCanonicalFormatter_NeverShowsALabel()
	{
		Assert.AreEqual(
			"Alt+Backslash",
			KeyDisplayTextFormatter.Default.GetDisplayText(Character(KeyCode.Backslash, KeyModifiers.Alt), TestKeyLayouts.German)
		);

		KeyStroke stroke = Character(KeyCode.Backslash, KeyModifiers.Alt);

		Assert.IsTrue(KeyStroke.TryParse(KeyDisplayTextFormatter.Default.GetDisplayText(stroke, TestKeyLayouts.German), out KeyStroke parsed));
		Assert.AreEqual(stroke, parsed);
	}

	[TestMethod]
	public void GetDisplayText_AChord_ResolvesEachStrokeByItsKind()
	{
		var chord = new KeyChord(Character(KeyCode.K), Position(KeyCode.W, KeyModifiers.None));

		Assert.AreEqual("Ctrl+K, Z", s_windows.GetDisplayText(chord, TestKeyLayouts.Azerty));
		Assert.AreEqual("Ctrl+K, [W]", s_windows.GetDisplayText(chord, layout: null));
	}

	[TestMethod]
	public void GetDisplayText_TheOverloadsWithNoLayout_PassNull()
	{
		Assert.AreEqual("Control+[W]", KeyDisplayTextFormatter.Default.GetDisplayText(new KeyChord(Position(KeyCode.W))));

		Assert.AreEqual(
			KeyDisplayTextFormatter.Default.GetDisplayText(Position(KeyCode.W), layout: null),
			KeyDisplayTextFormatter.Default.GetDisplayText(Position(KeyCode.W))
		);
	}

	/// <summary>A hook never receives a stroke by position: the base class resolves it first.</summary>
	[TestMethod]
	public void GetDisplayText_AHookOfADerivedFormatter_ReceivesOnlyStrokesByCharacterAndTheLayout()
	{
		var formatter = new RecordingFormatter();

		formatter.GetDisplayText(Position(KeyCode.W), TestKeyLayouts.Azerty);
		formatter.GetDisplayText(Position(KeyCode.W), layout: null);

		Assert.IsTrue(formatter.Strokes.TrueForAll(stroke => stroke.Kind == KeyStrokeKind.Character));
		Assert.HasCount(1, formatter.Strokes, "The stroke without a layout renders the canonical text and reaches no hook.");
		Assert.AreSame(TestKeyLayouts.Azerty, formatter.Layouts[0]);
	}

	private sealed class RecordingFormatter : KeyDisplayTextFormatter
	{
		internal List<KeyStroke> Strokes { get; } = [];

		internal List<KeyLayout?> Layouts { get; } = [];

		protected override string GetStrokeText(KeyStroke keyStroke, KeyLayout? layout)
		{
			Strokes.Add(keyStroke);
			Layouts.Add(layout);

			return base.GetStrokeText(keyStroke, layout);
		}
	}
}
