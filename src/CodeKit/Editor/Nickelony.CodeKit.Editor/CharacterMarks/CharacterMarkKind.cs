namespace Nickelony.CodeKit.Editor.CharacterMarks;

/// <summary>
/// The kind of a marked character, which a host turns on with an option
/// of its own in <see cref="CharacterMarkOptions"/>.
/// </summary>
public enum CharacterMarkKind
{
	/// <summary>
	/// A formatting control of the bidirectional algorithm: an embedding, an override, an isolate, or the pop of one.
	/// </summary>
	BidirectionalControl = 0,

	/// <summary>
	/// A character with no width, or that no font draws, such as a zero-width space, a joiner or a byte order mark
	/// in the text.
	/// </summary>
	Invisible = 1,

	/// <summary>A space that never breaks a line, which reads as a space where an ordinary one was meant.</summary>
	NoBreakSpace = 2,
}
