namespace Nickelony.Toolkit.KeyBindings;

/// <summary>
/// Tells how a <see cref="KeyStroke"/> names its key: by the character the active layout gives it, or by its place
/// on the keyboard.
/// </summary>
/// <remarks>
/// The <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/KeyPositionDesign.md">key position design</see>
/// owns the model and the reason for it.
/// The set is closed because a stroke names its key by the character that the layout gives it or by its place on the
/// keyboard, so a <see langword="switch"/> over it needs no default branch.
/// </remarks>
public enum KeyStrokeKind
{
	/// <summary>
	/// The key that the active layout reports for the press, so the binding follows the layout;
	/// the default of every stroke.
	/// </summary>
	Character = 0,

	/// <summary>
	/// The key that US QWERTY has at the place of the pressed key, so the binding keeps its place on every layout.
	/// </summary>
	/// <remarks>
	/// A position stroke names a key of the position set: a letter, a main-row digit, a punctuation key
	/// of the main block, or <see cref="KeyCode.IntlBackslash"/>.
	/// </remarks>
	Position = 1,
}
