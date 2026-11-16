using System.Globalization;

namespace Nickelony.Toolkit.KeyBindings.Tests;

[TestClass]
public sealed class KeyChordTests
{
	private static KeyStroke Ctrl(KeyCode key) => new(key, KeyModifiers.Control);

	[TestMethod]
	public void Constructor_StoresStrokesInPressOrder()
	{
		var chord = new KeyChord(Ctrl(KeyCode.K), new KeyStroke(KeyCode.S, KeyModifiers.None));

		Assert.AreEqual(2, chord.StrokeCount);
		Assert.IsTrue(chord.IsInitialized);
		Assert.AreEqual(Ctrl(KeyCode.K), chord.Strokes[0]);
		Assert.AreEqual(new KeyStroke(KeyCode.S, KeyModifiers.None), chord.Strokes[1]);
	}

	[TestMethod]
	public void Constructor_FromSequence_StoresStrokesInPressOrder()
	{
		List<KeyStroke> strokes = [Ctrl(KeyCode.K), Ctrl(KeyCode.S)];

		var chord = new KeyChord([.. strokes]);

		Assert.AreEqual(2, chord.StrokeCount);
		Assert.AreEqual(Ctrl(KeyCode.S), chord.Strokes[1]);
	}

	[TestMethod]
	public void Constructor_SingleStroke_IsAOneStrokeChord()
	{
		var chord = new KeyChord(Ctrl(KeyCode.S));

		Assert.AreEqual(1, chord.StrokeCount);
		Assert.IsTrue(chord.IsInitialized);
	}

	[TestMethod]
	public void Constructor_NoStrokes_Throws()
	{
		// Only an explicit empty sequence reaches the constructor; a no-argument call is the struct's
		// parameterless construction and yields the uninitialized default (pinned by DefaultValue_IsNotInitialized).
		Assert.ThrowsExactly<ArgumentException>(() => new KeyChord([]));
	}

	[TestMethod]
	public void Constructor_UninitializedStroke_Throws() => Assert.ThrowsExactly<ArgumentException>(() => new KeyChord(Ctrl(KeyCode.K), default));

	[TestMethod]
	public void Constructor_RepeatedStroke_BuildsTheChord()
	{
		var chord = new KeyChord(Ctrl(KeyCode.K), Ctrl(KeyCode.K));

		Assert.AreEqual(2, chord.StrokeCount);
		Assert.AreEqual(Ctrl(KeyCode.K), chord.Strokes[0]);
		Assert.AreEqual(Ctrl(KeyCode.K), chord.Strokes[1]);
	}

	[TestMethod]
	public void Constructor_SameStrokeThreeTimes_BuildsAChordOfThreeStrokes()
	{
		var stroke = new KeyStroke(KeyCode.A, KeyModifiers.None);

		var chord = new KeyChord(stroke, stroke, stroke);

		Assert.AreEqual(3, chord.StrokeCount);
		Assert.AreNotEqual(new KeyChord(stroke, stroke), chord);
	}

	[TestMethod]
	public void MaxStrokeCount_IsEight() => Assert.AreEqual(8, KeyChord.MaxStrokeCount);

	[TestMethod]
	public void Constructor_ExactlyTheCap_BuildsTheChord()
	{
		KeyStroke[] strokes = [.. Enumerable.Repeat(Ctrl(KeyCode.K), KeyChord.MaxStrokeCount)];

		var chord = new KeyChord(strokes);

		Assert.AreEqual(KeyChord.MaxStrokeCount, chord.StrokeCount);
	}

	[TestMethod]
	public void Constructor_OneStrokePastTheCap_ThrowsAndNamesTheCap()
	{
		KeyStroke[] strokes = [.. Enumerable.Repeat(Ctrl(KeyCode.K), KeyChord.MaxStrokeCount + 1)];

		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => new KeyChord(strokes));

		Assert.Contains(KeyChord.MaxStrokeCount.ToString(CultureInfo.InvariantCulture), exception.Message);
	}

	[TestMethod]
	public void Constructor_FromSpan_OneStrokePastTheCap_Throws()
	{
		KeyStroke[] strokes = [.. Enumerable.Repeat(Ctrl(KeyCode.K), KeyChord.MaxStrokeCount + 1)];
		Assert.ThrowsExactly<ArgumentException>(() => new KeyChord(new ReadOnlySpan<KeyStroke>(strokes)));
	}

	[TestMethod]
	public void TryParse_ExactlyTheCap_ReturnsTheChord()
	{
		string text = string.Join(' ', Enumerable.Repeat("A", KeyChord.MaxStrokeCount));

		Assert.IsTrue(KeyChord.TryParse(text, out KeyChord chord));
		Assert.AreEqual(KeyChord.MaxStrokeCount, chord.StrokeCount);
	}

	[TestMethod]
	public void TryParse_OneStrokePastTheCap_ReturnsFalseAndDefault()
	{
		string text = string.Join(' ', Enumerable.Repeat("A", KeyChord.MaxStrokeCount + 1));

		Assert.IsFalse(KeyChord.TryParse(text, out KeyChord chord));
		Assert.AreEqual(default, chord);
	}

	[TestMethod]
	public void Equals_ChordsThatRepeatAStrokeDifferInLength()
	{
		var single = new KeyChord(Ctrl(KeyCode.K));
		var twice = new KeyChord(Ctrl(KeyCode.K), Ctrl(KeyCode.K));

		Assert.AreNotEqual(single, twice);
		Assert.AreEqual(twice, new KeyChord(Ctrl(KeyCode.K), Ctrl(KeyCode.K)));
		Assert.AreEqual(twice.GetHashCode(), new KeyChord(Ctrl(KeyCode.K), Ctrl(KeyCode.K)).GetHashCode());
	}

	[TestMethod]
	public void Constructor_CopiesTheStrokeArray()
	{
		KeyStroke[] strokes = [Ctrl(KeyCode.K), Ctrl(KeyCode.S)];

		var chord = new KeyChord(strokes);

		strokes[1] = new KeyStroke(KeyCode.X, KeyModifiers.None);

		Assert.AreEqual(Ctrl(KeyCode.S), chord.Strokes[1]);
	}

	[TestMethod]
	public void DefaultValue_IsNotInitialized()
	{
		KeyChord chord = default;

		Assert.IsFalse(chord.IsInitialized);
		Assert.AreEqual(0, chord.StrokeCount);
		Assert.IsTrue(chord.Strokes.IsEmpty);

		// A no-argument creation stays the uninitialized default; only the explicit empty sequence reaches
		// the constructor and is rejected.
		Assert.AreEqual(chord, new KeyChord());
	}

	[TestMethod]
	public void ImplicitConversion_FromStroke_CreatesAOneStrokeChord()
	{
		KeyChord chord = new KeyStroke(KeyCode.S, KeyModifiers.Control);

		Assert.IsTrue(chord.IsInitialized);
		Assert.AreEqual(1, chord.StrokeCount);
		Assert.AreEqual(new KeyStroke(KeyCode.S, KeyModifiers.Control), chord.Strokes[0]);
	}

	[TestMethod]
	public void Equality_ComparesStrokesInOrder()
	{
		var chord = new KeyChord(Ctrl(KeyCode.K), Ctrl(KeyCode.S));

		Assert.AreEqual(chord, new KeyChord(Ctrl(KeyCode.K), Ctrl(KeyCode.S)));
		Assert.AreNotEqual(chord, new KeyChord(Ctrl(KeyCode.S), Ctrl(KeyCode.K)));
		Assert.AreNotEqual(chord, new KeyChord(Ctrl(KeyCode.K)));
		Assert.IsTrue(chord == new KeyChord(Ctrl(KeyCode.K), Ctrl(KeyCode.S)));
		Assert.IsTrue(chord != new KeyChord(Ctrl(KeyCode.K), Ctrl(KeyCode.F)));
	}

	[TestMethod]
	public void GetHashCode_EqualChords_AreInterchangeableInHashSet()
	{
		var chords = new HashSet<KeyChord>
		{
			new(Ctrl(KeyCode.K), Ctrl(KeyCode.S)),
			new(Ctrl(KeyCode.K), Ctrl(KeyCode.S)),
			new(Ctrl(KeyCode.K), Ctrl(KeyCode.F)),
			default,
		};

		Assert.HasCount(3, chords);
	}

	[TestMethod]
	public void ToString_RendersTheStrokesWithTheNeutralFormatter()
	{
		Assert.AreEqual("Control+K, S", new KeyChord(Ctrl(KeyCode.K), new KeyStroke(KeyCode.S, KeyModifiers.None)).ToString());
		Assert.AreEqual("Control+Shift+S", new KeyChord(new KeyStroke(KeyCode.S, KeyModifiers.Control | KeyModifiers.Shift)).ToString());

		Assert.AreEqual(
			"A, A, A",

			new KeyChord(
				new KeyStroke(KeyCode.A, KeyModifiers.None),
				new KeyStroke(KeyCode.A, KeyModifiers.None),
				new KeyStroke(KeyCode.A, KeyModifiers.None)
			).ToString()
		);

		Assert.AreEqual("Control+1", new KeyChord(Ctrl(KeyCode.D1)).ToString());
		Assert.AreEqual("Control+K", ((KeyChord)Ctrl(KeyCode.K)).ToString());
	}

	[TestMethod]
	public void ToString_OfTheDefaultValue_IsEmpty() => Assert.AreEqual(string.Empty, default(KeyChord).ToString());

	[TestMethod]
	[DataRow("Ctrl+K, S")]
	[DataRow("Ctrl+K, Ctrl+K")]
	[DataRow("Alt+Shift+F12")]
	[DataRow("Meta+Enter")]
	[DataRow("Ctrl+0, 9")]
	public void ToString_ReadsBackThroughTryParse(string typed)
	{
		Assert.IsTrue(KeyChord.TryParse(typed, out KeyChord chord));
		Assert.IsTrue(KeyChord.TryParse(chord.ToString(), out KeyChord readBack));
		Assert.AreEqual(chord, readBack);
	}

	// ---- Typed-text parse ----

	[TestMethod]
	[DataRow("Ctrl+K Ctrl+S")]
	[DataRow("ctrl+k ctrl+s")]
	[DataRow("Ctrl+K, Ctrl+S")]
	[DataRow("ctrl+k,ctrl+s")]
	[DataRow("  CTRL + K ,  CTRL + S  ")]
	[DataRow("Ctrl + K Ctrl + S")]
	[DataRow("Ctrl+K\tCtrl+S")]
	public void TryParse_TwoStrokeText_ReturnsTheChord(string text)
	{
		var expected = new KeyChord(Ctrl(KeyCode.K), Ctrl(KeyCode.S));

		Assert.IsTrue(KeyChord.TryParse(text, out KeyChord chord), $"'{text}' does not parse.");
		Assert.AreEqual(expected, chord);
	}

	[TestMethod]
	public void TryParse_SingleStrokeText_ReturnsAOneStrokeChord()
	{
		Assert.IsTrue(KeyChord.TryParse("Alt+F4", out KeyChord chord));
		Assert.AreEqual(1, chord.StrokeCount);
		Assert.AreEqual(new KeyStroke(KeyCode.F4, KeyModifiers.Alt), chord.Strokes[0]);
	}

	[TestMethod]
	public void TryParse_TwoStrokeTextWithoutModifiers_ReturnsBothStrokes()
	{
		// "Ctrl+K Z" is a legitimate two-stroke chord: the continuation stroke carries no modifier of its own.
		Assert.IsTrue(KeyChord.TryParse("Ctrl+K Z", out KeyChord chord));
		Assert.AreEqual(new KeyChord(Ctrl(KeyCode.K), new KeyStroke(KeyCode.Z, KeyModifiers.None)), chord);
	}

	[TestMethod]
	[DataRow("Ctrl+K Ctrl+S Enter")]
	[DataRow("Ctrl+K, Ctrl+S, Enter")]
	[DataRow("Ctrl + K  Ctrl + S  Enter")]
	public void TryParse_ThreeStrokeText_ReturnsTheFullChord(string text)
	{
		var expected = new KeyChord(Ctrl(KeyCode.K), Ctrl(KeyCode.S), new KeyStroke(KeyCode.Enter, KeyModifiers.None));

		Assert.IsTrue(KeyChord.TryParse(text, out KeyChord chord), $"'{text}' does not parse.");
		Assert.AreEqual(expected, chord);
	}

	[TestMethod]
	[DataRow("Ctrl+K Ctrl+K", 2)]
	[DataRow("Ctrl+K, Ctrl+K", 2)]
	[DataRow("A A A", 3)]
	public void TryParse_RepeatedStroke_ReturnsTheChordWithEveryStroke(string text, int expectedStrokeCount)
	{
		Assert.IsTrue(KeyChord.TryParse(text, out KeyChord chord), $"'{text}' does not parse.");
		Assert.AreEqual(expectedStrokeCount, chord.StrokeCount);
	}

	[TestMethod]
	[DataRow("Ctrl+K,", 1)]
	[DataRow("Ctrl+K,, Ctrl+S", 2)]
	[DataRow("Ctrl+K  Ctrl+S", 2)]
	public void TryParse_StraySeparators_AreTolerated(string text, int expectedStrokeCount)
	{
		Assert.IsTrue(KeyChord.TryParse(text, out KeyChord chord), $"'{text}' does not parse.");

		// The stray separator does not add a stroke; the chord is the strokes that were actually named.
		Assert.AreEqual(expectedStrokeCount, chord.StrokeCount, $"'{text}' has the wrong stroke count.");
	}

	[TestMethod]
	[DataRow(null)]
	[DataRow("")]
	[DataRow("   ")]
	[DataRow(",,,")]
	[DataRow("Ctrl")]
	public void TryParse_InvalidChordText_ReturnsFalseAndDefault(string? text)
	{
		Assert.IsFalse(KeyChord.TryParse(text, out KeyChord chord), $"'{text}' must not parse.");
		Assert.AreEqual(default, chord);
	}

	/// <summary>
	/// Pins the round-trip the typed-text grammar exists for: the default formatter's own output is accepted and yields
	/// the stroke it was rendered from, for every key and every modifier combination.
	/// </summary>
	[TestMethod]
	public void TryParse_DefaultDisplayText_RoundTripsEveryStroke()
	{
		foreach (KeyCode keyCode in Enum.GetValues<KeyCode>())
		{
			for (int mask = 0; mask < 16; mask++)
			{
				if (!KeyStroke.TryCreate(keyCode, (KeyModifiers)mask, out KeyStroke stroke))
					continue;

				string displayText = KeyDisplayTextFormatter.Default.GetDisplayText(stroke);

				Assert.IsTrue(KeyStroke.TryParse(displayText, out KeyStroke parsed), $"'{displayText}' does not parse.");
				Assert.AreEqual(stroke, parsed, $"'{displayText}' does not round-trip.");
			}
		}
	}

	[TestMethod]
	public void TryParse_DefaultDisplayText_RoundTripsChords()
	{
		KeyChord[] chords =
		[
			new(Ctrl(KeyCode.K), Ctrl(KeyCode.K)),

			new(
				new KeyStroke(KeyCode.A, KeyModifiers.None),
				new KeyStroke(KeyCode.A, KeyModifiers.None),
				new KeyStroke(KeyCode.A, KeyModifiers.None)
			),

			new(Ctrl(KeyCode.K), Ctrl(KeyCode.S)),
			new(Ctrl(KeyCode.K), new KeyStroke(KeyCode.F, KeyModifiers.None)),
			new(new KeyStroke(KeyCode.F4, KeyModifiers.Alt)),
			new(Ctrl(KeyCode.K), new KeyStroke(KeyCode.D5, KeyModifiers.Shift), new KeyStroke(KeyCode.Enter, KeyModifiers.None)),
		];

		foreach (KeyChord chord in chords)
		{
			string displayText = KeyDisplayTextFormatter.Default.GetDisplayText(chord);

			Assert.IsTrue(KeyChord.TryParse(displayText, out KeyChord parsed), $"'{displayText}' does not parse.");
			Assert.AreEqual(chord, parsed, $"'{displayText}' does not round-trip.");
		}
	}
}
