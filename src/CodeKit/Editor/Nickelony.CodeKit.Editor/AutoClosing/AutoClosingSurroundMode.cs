namespace Nickelony.CodeKit.Editor.AutoClosing;

/// <summary>
/// Determines which pair kinds wrap a selection when the opening token is typed over it, as VS Code's
/// <c>autoSurround</c> setting does.
/// </summary>
/// <remarks>
/// The enum can grow as the surround rule learns another group of pairs, and an existing value keeps its meaning.
/// </remarks>
public enum AutoClosingSurroundMode
{
	/// <summary>Each pair decides through <see cref="AutoClosingPair.WrapSelection"/>.</summary>
	LanguageDefined = 0,

	/// <summary>
	/// Only a pair of kind <see cref="AutoClosingPairKind.Quote"/> that opts
	/// in through <see cref="AutoClosingPair.WrapSelection"/> wraps.
	/// </summary>
	Quotes = 1,

	/// <summary>
	/// Only a pair of kind <see cref="AutoClosingPairKind.Bracket"/> that opts
	/// in through <see cref="AutoClosingPair.WrapSelection"/> wraps.
	/// </summary>
	Brackets = 2,

	/// <summary>
	/// No pair wraps, so typing an opening token over a selection replaces it through normal text input.
	/// </summary>
	Never = 3,
}
