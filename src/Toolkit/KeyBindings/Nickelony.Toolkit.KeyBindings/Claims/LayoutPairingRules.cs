namespace Nickelony.Toolkit.KeyBindings;

/// <summary>The rules that tell whether two strokes or two chords name one key under a keyboard layout.</summary>
/// <remarks>
/// <para>
/// Two chords collide when their strokes pair up one to one and every pair names the same key with the same modifiers.
/// A pair is the same key when both strokes are by character and the keys are equal, when both are by position
/// and the places are equal, or, for one of each, when the layout gives the place the key of the stroke by character.
/// Two places that a layout maps to one key stay two places, so a conflict between them would be false.
/// </para>
/// <para>
/// <see cref="Normalize(KeyChord, KeyLayout)"/> replaces each place the layout knows by the stroke by character
/// of its key. Equal normalized chords are the candidates of a collision, and <see cref="ChordsPair"/> confirms
/// each candidate.
/// </para>
/// </remarks>
internal static class LayoutPairingRules
{
	/// <summary>Determines whether two strokes name the same key with the same modifiers under a layout.</summary>
	internal static bool NameSameKey(KeyStroke first, KeyStroke second, KeyLayout layout)
	{
		if (first.Modifiers != second.Modifiers)
			return false;

		if (first.Kind == second.Kind)
			return first.Key == second.Key;

		KeyStroke position = first.Kind == KeyStrokeKind.Position ? first : second;
		KeyStroke character = first.Kind == KeyStrokeKind.Position ? second : first;

		return layout.GetKey(position.Key) is { } key && key == character.Key;
	}

	/// <summary>
	/// Determines whether two chords have the same number of strokes and each stroke pair names one key under a layout.
	/// </summary>
	internal static bool ChordsPair(KeyChord first, KeyChord second, KeyLayout layout)
	{
		if (first.StrokeCount != second.StrokeCount)
			return false;

		return LeadingStrokesPair(first.Strokes, second.Strokes, layout);
	}

	/// <summary>
	/// Determines whether a chord is shorter than another and its strokes pair with the leading strokes
	/// of the other under a layout.
	/// </summary>
	internal static bool IsStrictPrefixOf(KeyChord prefix, KeyChord chord, KeyLayout layout) =>
		prefix.StrokeCount < chord.StrokeCount && LeadingStrokesPair(prefix.Strokes, chord.Strokes, layout);

	/// <summary>
	/// Returns the chord with each stroke by position that the layout knows replaced by the stroke by character
	/// of the key it gives.
	/// </summary>
	internal static KeyChord Normalize(KeyChord chord, KeyLayout layout)
	{
		if (!ContainsPosition(chord))
			return chord;

		ReadOnlySpan<KeyStroke> strokes = chord.Strokes;
		Span<KeyStroke> normalized = stackalloc KeyStroke[strokes.Length];

		for (int index = 0; index < strokes.Length; index++)
			normalized[index] = Normalize(strokes[index], layout);

		return new KeyChord(normalized);
	}

	/// <summary>
	/// Returns the stroke by character of the key a layout gives the place of a stroke by position; any other stroke
	/// is returned as it is.
	/// </summary>
	internal static KeyStroke Normalize(KeyStroke stroke, KeyLayout layout) =>
		stroke.Kind == KeyStrokeKind.Position && layout.GetKey(stroke.Key) is { } key ? new KeyStroke(key, stroke.Modifiers) : stroke;

	/// <summary>Determines whether a chord holds a stroke by position.</summary>
	internal static bool ContainsPosition(KeyChord chord)
	{
		foreach (KeyStroke stroke in chord.Strokes)
		{
			if (stroke.Kind == KeyStrokeKind.Position)
				return true;
		}

		return false;
	}

	private static bool LeadingStrokesPair(ReadOnlySpan<KeyStroke> first, ReadOnlySpan<KeyStroke> second, KeyLayout layout)
	{
		for (int index = 0; index < first.Length; index++)
		{
			if (!NameSameKey(first[index], second[index], layout))
				return false;
		}

		return true;
	}
}
