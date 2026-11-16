using System.Collections.Frozen;

namespace Nickelony.Toolkit.KeyBindings;

/// <summary>
/// Maps each place of the keyboard to the key that the active keyboard layout gives it, and each punctuation key
/// to the label of its cap.
/// </summary>
/// <remarks>
/// <para>
/// A stroke by position names the key that US QWERTY has at a place, and a layout says which key
/// the user finds there: the place <c>Z</c> holds <c>W</c> on AZERTY and <c>Y</c> on QWERTZ.
/// </para>
/// <para>
/// The key and the label differ, because the key is what the platform reports and the label
/// is what the cap says. On a German layout under Windows, the key at the <see cref="KeyCode.Backslash"/> place
/// is the one that the platform calls <see cref="KeyCode.Slash"/>, and its cap says <c>#</c>. Conflicts compare keys,
/// and a display shows a label only for a punctuation key.
/// </para>
/// <para>
/// A layout is immutable. A source that learns a layout builds a new instance and swaps it, so a reader on any thread
/// holds one consistent table.
/// </para>
/// </remarks>
public sealed class KeyLayout
{
	private readonly FrozenDictionary<KeyCode, KeyCode> _keysByPosition;
	private readonly FrozenDictionary<KeyCode, string> _labelsByKey;

	/// <param name="keysByPosition">
	/// The key that the layout gives each place; every place is a key of the position set.
	/// </param>
	/// <param name="labelsByKey">The label of the cap of each key that has one, such as <c>;</c> or <c>^</c>.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="keysByPosition"/> or <paramref name="labelsByKey"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// A place of <paramref name="keysByPosition"/> is not a key of the position set, a key of either table
	/// is not a defined <see cref="KeyCode"/> member or is a gesture, or a label is empty.
	/// </exception>
	/// <remarks>
	/// The constructor copies both tables.
	/// </remarks>
	public KeyLayout(IReadOnlyDictionary<KeyCode, KeyCode> keysByPosition, IReadOnlyDictionary<KeyCode, string> labelsByKey)
	{
		ArgumentNullException.ThrowIfNull(keysByPosition);
		ArgumentNullException.ThrowIfNull(labelsByKey);

		foreach ((KeyCode position, KeyCode key) in keysByPosition)
		{
			if (!KeyCodeRules.IsPosition(position))
				throw new ArgumentException($"The place {position} is not a key of the position set.", nameof(keysByPosition));

			if (!Enum.IsDefined(key) || KeyCodeRules.IsGesture(key))
				throw new ArgumentException($"The key at the place {position} must be a defined key.", nameof(keysByPosition));
		}

		foreach ((KeyCode key, string label) in labelsByKey)
		{
			if (!Enum.IsDefined(key) || KeyCodeRules.IsGesture(key))
				throw new ArgumentException($"The label belongs to {key}, which is no key.", nameof(labelsByKey));

			if (string.IsNullOrWhiteSpace(label))
				throw new ArgumentException($"The label of {key} must not be empty.", nameof(labelsByKey));
		}

		_keysByPosition = keysByPosition.ToFrozenDictionary();
		_labelsByKey = labelsByKey.ToFrozenDictionary();
	}

	/// <summary>
	/// The layout in which each place holds its own key, which a service with no layout source reads.
	/// </summary>
	/// <remarks>
	/// The layout has no labels, because the key names that the package prints are the caps of a US keyboard.
	/// </remarks>
	public static KeyLayout UsQwerty { get; } = CreateUsQwerty();

	/// <summary>Returns the key that the layout gives a place.</summary>
	/// <param name="position">The place, named by the key that US QWERTY has there.</param>
	/// <returns>The key of the place, or <see langword="null"/> when the layout does not know the place.</returns>
	public KeyCode? GetKey(KeyCode position) => _keysByPosition.TryGetValue(position, out KeyCode key) ? key : null;

	/// <summary>Returns the label of the cap of a punctuation key.</summary>
	/// <param name="key">The key, as the platform reports it.</param>
	/// <returns>
	/// The label, such as <c>;</c> or <c>^</c>, or <see langword="null"/> when the layout has none for the key.
	/// </returns>
	public string? GetLabel(KeyCode key) => _labelsByKey.TryGetValue(key, out string? label) ? label : null;

	private static KeyLayout CreateUsQwerty()
	{
		var keys = new Dictionary<KeyCode, KeyCode>();

		foreach (KeyCode key in Enum.GetValues<KeyCode>())
		{
			if (KeyCodeRules.IsPosition(key))
				keys[key] = key;
		}

		return new KeyLayout(keys, new Dictionary<KeyCode, string>());
	}
}
