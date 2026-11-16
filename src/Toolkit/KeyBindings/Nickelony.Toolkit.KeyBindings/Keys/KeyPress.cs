namespace Nickelony.Toolkit.KeyBindings;

/// <summary>
/// Represents what an input event reports for one key press: the character key, the position and the modifiers.
/// </summary>
/// <remarks>
/// <para>
/// A press reads as up to two strokes: <see cref="CharacterStroke"/> and, when the key
/// has a place on the keyboard, <see cref="PositionStroke"/>.
/// The dispatcher settles one reading per press. The constructor validates its parts,
/// so a press that no event could produce cannot exist, and the <see langword="default"/> value is uninitialized,
/// as the <see langword="default"/> stroke is, and dispatches nothing.
/// </para>
/// <para>
/// A press with a position and no key is allowed, because a dead key, a key that an input method processed and a key
/// with no <see cref="KeyCode"/> still have a place on the keyboard, and a binding by position can name it.
/// </para>
/// </remarks>
public readonly struct KeyPress : IEquatable<KeyPress>
{
	// The default value of an unset reading is zero, which is no KeyCode member.
	private readonly KeyCode _key;
	private readonly KeyCode _position;

	/// <param name="key">
	/// The key that the active layout reports for the press, or <see langword="null"/> when the platform reports none.
	/// </param>
	/// <param name="position">
	/// The key that US QWERTY has at the place of the pressed key, or <see langword="null"/> when the key
	/// has no position.
	/// </param>
	/// <param name="modifiers">The modifier flags held with the press.</param>
	/// <exception cref="ArgumentException">
	/// The press is invalid, because one of these holds:
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// Both <paramref name="key"/> and <paramref name="position"/> are <see langword="null"/>.
	/// </description>
	/// </item>
	/// <item><description><paramref name="key"/> is not a defined <see cref="KeyCode"/> member.</description></item>
	/// <item><description><paramref name="position"/> is not a key of the position set.</description></item>
	/// <item>
	/// <description><paramref name="key"/> is a gesture and <paramref name="position"/> is set.</description>
	/// </item>
	/// <item><description><paramref name="modifiers"/> sets undefined flags.</description></item>
	/// <item>
	/// <description>
	/// <paramref name="key"/> is the double tap of a modifier and <paramref name="modifiers"/>
	/// is not <see cref="KeyModifiers.None"/>.
	/// </description>
	/// </item>
	/// </list>
	/// </exception>
	public KeyPress(KeyCode? key, KeyCode? position, KeyModifiers modifiers)
	{
		if (key is null && position is null)
			throw new ArgumentException("A key press needs a key, a position, or both.", nameof(key));

		if (key is { } value)
		{
			if (!Enum.IsDefined(value))
				throw new ArgumentException("A key press must use a defined KeyCode member.", nameof(key));

			if (KeyCodeRules.IsGesture(value) && position is not null)
				throw new ArgumentException("A gesture has no position.", nameof(position));

			if (KeyCodeRules.IsDoubleTap(value) && modifiers != KeyModifiers.None)
				throw new ArgumentException("The double tap of a modifier takes no modifiers.", nameof(modifiers));
		}

		if (position is { } place && !KeyCodeRules.IsPosition(place))
			throw new ArgumentException("A key press by position must name a key of the position set.", nameof(position));

		if (modifiers.HasUndefinedFlags())
			throw new ArgumentException("A key press must not use undefined modifier flags.", nameof(modifiers));

		_key = key ?? default;
		_position = position ?? default;

		Modifiers = modifiers;
	}

	/// <summary>
	/// The key that the active layout reports for the press, or <see langword="null"/> when the platform reports none.
	/// </summary>
	public KeyCode? Key => _key == default ? null : _key;

	/// <summary>
	/// The key that US QWERTY has at the place of the pressed key, or <see langword="null"/> when the key
	/// has no position.
	/// </summary>
	public KeyCode? Position => _position == default ? null : _position;

	/// <summary>The modifier flags held with the press.</summary>
	public KeyModifiers Modifiers { get; }

	/// <summary>
	/// Whether the press carries a reading; <see langword="false"/> for the <see langword="default"/> value.
	/// </summary>
	public bool IsInitialized => _key != default || _position != default;

	/// <summary>
	/// The reading of the press by character, or <see langword="null"/> when the platform reports no key.
	/// </summary>
	public KeyStroke? CharacterStroke => _key == default ? null : new KeyStroke(_key, Modifiers);

	/// <summary>The reading of the press by position, or <see langword="null"/> when the key has no position.</summary>
	public KeyStroke? PositionStroke => _position == default ? null : new KeyStroke(_position, Modifiers, KeyStrokeKind.Position);

	/// <summary>Converts a stroke to the press that reads as it.</summary>
	/// <param name="stroke">The stroke to convert.</param>
	/// <returns>
	/// A press with the key of a stroke by character, or with the position of a stroke by position, and the modifiers
	/// of the stroke; the <see langword="default"/> press for the <see langword="default"/> stroke.
	/// </returns>
	/// <remarks>
	/// The conversion is total, and a gesture is a stroke by character, so a caller that dispatches a mouse gesture
	/// or the double tap of a modifier passes its stroke as it is.
	/// </remarks>
	public static implicit operator KeyPress(KeyStroke stroke)
	{
		if (!stroke.IsInitialized)
			return default;

		return stroke.Kind == KeyStrokeKind.Position
			? new KeyPress(key: null, position: stroke.Key, stroke.Modifiers)
			: new KeyPress(key: stroke.Key, position: null, stroke.Modifiers);
	}

	/// <summary>Determines whether two presses carry the same readings and modifiers.</summary>
	public static bool operator ==(KeyPress left, KeyPress right) => left.Equals(right);

	/// <summary>Determines whether two presses differ in a reading or in the modifiers.</summary>
	public static bool operator !=(KeyPress left, KeyPress right) => !left.Equals(right);

	/// <inheritdoc/>
	public bool Equals(KeyPress other) => _key == other._key && _position == other._position && Modifiers == other.Modifiers;

	/// <inheritdoc/>
	public override bool Equals(object? obj) => obj is KeyPress other && Equals(other);

	/// <inheritdoc/>
	public override int GetHashCode() => HashCode.Combine(_key, _position, Modifiers);

	/// <summary>Renders each reading with the canonical names, such as <c>Control+Z (Control+[W])</c>.</summary>
	/// <returns>
	/// The text of the readings for a log line or a debugger, or an empty string
	/// for the <see langword="default"/> value.
	/// </returns>
	public override string ToString()
	{
		return (CharacterStroke, PositionStroke) switch
		{
			({ } character, { } position) => $"{character} ({position})",
			({ } character, null) => character.ToString(),
			(null, { } position) => position.ToString(),
			_ => string.Empty,
		};
	}
}
