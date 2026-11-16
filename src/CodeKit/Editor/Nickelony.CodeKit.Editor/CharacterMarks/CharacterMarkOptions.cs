namespace Nickelony.CodeKit.Editor.CharacterMarks;

/// <summary>
/// Which kinds of character <see cref="CharacterMarkOperations"/> marks, and whether it marks them inside comments
/// and strings.
/// </summary>
/// <remarks>
/// Each kind has an option of its own, so a kind that a later release adds is off until a host
/// turns it on. The options that leave out comments and strings read the comment syntax that the scan is given,
/// so without one every character is code.
/// </remarks>
public sealed record CharacterMarkOptions
{
	/// <summary>Marks every kind of character, in code, comments and strings.</summary>
	public static CharacterMarkOptions Default { get; } = new();

	/// <summary>
	/// Whether the bidirectional formatting controls are marked, which can make source read in another order
	/// than it compiles.
	/// </summary>
	public bool MarkBidirectionalControls { get; init; } = true;

	/// <summary>Whether the zero-width and the other invisible characters are marked.</summary>
	public bool MarkInvisibleCharacters { get; init; } = true;

	/// <summary>Whether the no-break spaces are marked.</summary>
	public bool MarkNoBreakSpaces { get; init; } = true;

	/// <summary>Whether a character inside a comment is marked.</summary>
	public bool MarkInComments { get; init; } = true;

	/// <summary>Whether a character inside a string literal is marked.</summary>
	public bool MarkInStrings { get; init; } = true;
}
