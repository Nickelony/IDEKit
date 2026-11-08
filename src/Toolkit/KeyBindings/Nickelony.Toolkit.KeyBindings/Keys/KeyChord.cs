using System.Globalization;
using System.Text.RegularExpressions;

namespace Nickelony.Toolkit.KeyBindings;

/// <summary>Represents an ordered sequence of one or more <see cref="KeyStroke"/> values, typed in succession.</summary>
/// <remarks>
/// A chord is the unit a binding is declared in: <c>Control+K, S</c> is two strokes, each carrying its own modifiers.
/// A single stroke is the one-stroke chord <see cref="KeyStroke"/> converts to implicitly; a chord holds at least one initialized stroke.
/// A stroke may repeat, so <c>Control+K, Control+K</c> and <c>A, A, A</c> are chords. The <see langword="default"/> value has no strokes and reports
/// <see cref="IsInitialized"/> as <see langword="false"/>.
/// </remarks>
public readonly partial struct KeyChord : IEquatable<KeyChord>
{
	private readonly KeyStroke[]? _strokes;

	// The hash is derived only from the strokes, which never change after construction, so it is computed once
	// per chord instead of on every lookup that uses the chord as a key.
	private readonly int _hashCode;

	/// <summary>The separators that end one stroke and start the next in the typed-text grammar.</summary>
	private static readonly char[] s_strokeSeparators = [' ', '\t', ','];

	/// <summary>
	/// Matches the whitespace that spaces out the <c>+</c> join inside a single stroke, so the match can be replaced with a bare <c>+</c>
	/// before the stroke separators split the text into strokes.
	/// </summary>
	[GeneratedRegex(@"\s+\+\s*|\s*\+\s+", RegexOptions.CultureInvariant)]
	private static partial Regex WhitespaceAroundPlus();

	/// <param name="strokes">The strokes in press order; must contain at least one initialized stroke.</param>
	/// <exception cref="ArgumentNullException"><paramref name="strokes"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="strokes"/> is empty, contains an uninitialized stroke, or holds more than <see cref="MaxStrokeCount"/> strokes.
	/// </exception>
	public KeyChord(params KeyStroke[] strokes)
	{
		ArgumentNullException.ThrowIfNull(strokes);

		ValidateStrokes(strokes);

		// The strokes are copied so later mutation of the caller's array cannot alter the chord.
		_strokes = [.. strokes];
		_hashCode = ComputeHashCode(_strokes);
	}

	/// <param name="strokes">The strokes in press order; validated exactly like the public constructor.</param>
	/// <exception cref="ArgumentException">
	/// <paramref name="strokes"/> is empty, contains an uninitialized stroke, or holds more than <see cref="MaxStrokeCount"/> strokes.
	/// </exception>
	internal KeyChord(ReadOnlySpan<KeyStroke> strokes)
	{
		ValidateStrokes(strokes);

		// The span is copied so the chord owns its strokes independently of the caller's buffer.
		_strokes = strokes.ToArray();
		_hashCode = ComputeHashCode(_strokes);
	}

	/// <summary>The largest number of strokes a chord may hold.</summary>
	/// <remarks>
	/// Both constructors throw <see cref="ArgumentException"/> past the cap, <see cref="TryParse(string?, out KeyChord)"/> returns
	/// <see langword="false"/> for text that holds more strokes, and a persisted override binding with more strokes is skipped. The cap
	/// keeps a hostile or corrupt document from building an unbounded chord, and it is far above any chord a user types.
	/// </remarks>
	public static int MaxStrokeCount { get; } = 8;

	/// <summary>The number of strokes in the chord; <c>0</c> for the <see langword="default"/> value.</summary>
	public int StrokeCount => _strokes?.Length ?? 0;

	/// <summary>The strokes in press order; empty for the <see langword="default"/> value.</summary>
	/// <remarks>
	/// The span points at the chord's own storage, so it is valid only for the value it was read from and must not be captured
	/// across an <see langword="await"/> or a <see langword="yield"/> boundary.
	/// </remarks>
	public ReadOnlySpan<KeyStroke> Strokes => _strokes ?? [];

	public bool IsInitialized => _strokes is { Length: > 0 };

	/// <summary>Converts a single key stroke to the one-stroke chord that represents it.</summary>
	/// <param name="stroke">The key stroke to convert.</param>
	/// <returns>A chord that contains <paramref name="stroke"/> as its only stroke.</returns>
	public static implicit operator KeyChord(KeyStroke stroke) => new(stroke);

	/// <summary>Tries to parse a chord from text a user typed, such as <c>Ctrl+K Ctrl+S</c> or <c>ctrl+k, ctrl+s</c>.</summary>
	/// <param name="text">The text to parse.</param>
	/// <param name="keyChord">
	/// The parsed chord when the method returns <see langword="true"/>; otherwise, the <see langword="default"/> chord.
	/// </param>
	/// <returns><see langword="true"/> when the text is a valid chord; otherwise, <see langword="false"/>.</returns>
	/// <remarks>
	/// <para>
	/// This is an input grammar for typed text, not the persisted override format. Strokes are separated by a space, a tab, or a comma,
	/// and each one is parsed by <see cref="KeyStroke.TryParse(string?, out KeyStroke)"/>. A run of separators is tolerated, and a stroke may repeat,
	/// as in <c>Ctrl+K Ctrl+K</c>, up to <see cref="MaxStrokeCount"/> strokes. The text is what <c>KeyDisplayTextFormatter</c> renders, so a chord round-trips through that display text.
	/// </para>
	/// </remarks>
	public static bool TryParse(string? text, out KeyChord keyChord)
	{
		keyChord = default;

		if (string.IsNullOrWhiteSpace(text))
			return false;

		string[] strokeTexts = WhitespaceAroundPlus()
			.Replace(text, "+")
			.Split(s_strokeSeparators, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

		if (strokeTexts.Length == 0 || strokeTexts.Length > MaxStrokeCount)
			return false;

		var strokes = new List<KeyStroke>(strokeTexts.Length);

		foreach (string strokeText in strokeTexts)
		{
			if (!KeyStroke.TryParse(strokeText, out KeyStroke stroke))
				return false;

			strokes.Add(stroke);
		}

		keyChord = new KeyChord([.. strokes]);
		return true;
	}

	/// <summary>Determines whether two chords contain the same strokes in the same order.</summary>
	public static bool operator ==(KeyChord left, KeyChord right) => left.Equals(right);

	/// <summary>Determines whether two chords differ in their strokes or in their stroke order.</summary>
	public static bool operator !=(KeyChord left, KeyChord right) => !left.Equals(right);

	/// <inheritdoc/>
	public bool Equals(KeyChord other) => Strokes.SequenceEqual(other.Strokes);

	/// <inheritdoc/>
	public override bool Equals(object? obj) => obj is KeyChord other && Equals(other);

	/// <inheritdoc/>
	public override int GetHashCode() => _hashCode;

	/// <summary>Renders the strokes with the canonical names, joined by a comma and a space, such as <c>Control+K, S</c>.</summary>
	/// <returns>
	/// The text <see cref="TryParse(string?, out KeyChord)"/> reads back, or an empty string for the <see langword="default"/> value.
	/// </returns>
	/// <remarks>
	/// The text is for a log line or a debugger and equals what <c>KeyDisplayTextFormatter.Default</c> renders; each stroke renders
	/// as <see cref="KeyStroke.ToString"/> does. It ignores the host's platform profile, so a window shows a chord through the host's own formatter.
	/// </remarks>
	public override string ToString() => _strokes is null ? string.Empty : string.Join(", ", _strokes);

	private static int ComputeHashCode(ReadOnlySpan<KeyStroke> strokes)
	{
		var hash = new HashCode();

		foreach (KeyStroke stroke in strokes)
			hash.Add(stroke);

		return hash.ToHashCode();
	}

	private static void ValidateStrokes(ReadOnlySpan<KeyStroke> strokes)
	{
		if (strokes.IsEmpty)
			throw new ArgumentException("A key chord must contain at least one stroke.", nameof(strokes));

		if (strokes.Length > MaxStrokeCount)
		{
			throw new ArgumentException(
				$"A key chord must not contain more than {MaxStrokeCount.ToString(CultureInfo.InvariantCulture)} strokes.",
				nameof(strokes)
			);
		}

		foreach (KeyStroke stroke in strokes)
		{
			if (!stroke.IsInitialized)
				throw new ArgumentException("A key chord must not contain an uninitialized stroke.", nameof(strokes));
		}
	}
}
