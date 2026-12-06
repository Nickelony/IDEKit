namespace Nickelony.CodeKit.Text.Identifiers;

/// <summary>Determines how an identifier range is located relative to an offset.</summary>
/// <remarks>
/// The enum can grow as the lookup learns another way to locate a range relative to an offset, and an existing value
/// keeps its meaning.
/// </remarks>
public enum IdentifierRangeMode
{
	/// <summary>
	/// Locates the token at the clamped offset; when the offset is not a token character, the immediately preceding
	/// token is preferred when it starts with a token-start character.
	/// </summary>
	Touching = 0,

	/// <summary>Locates the token that ends at the offset.</summary>
	/// <remarks>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// The character immediately before the offset must be accepted by the part-character rule.
	/// </description>
	/// </item>
	/// <item><description>The span never extends past the offset.</description></item>
	/// <item>
	/// <description>
	/// The token may begin with a continuation character that the policy does not accept as a token start.
	/// </description>
	/// </item>
	/// </list>
	/// </remarks>
	EndingAtOffset = 1,

	/// <summary>Locates the token that contains the character at the clamped offset.</summary>
	/// <remarks>
	/// When that character is not a token character, no token is reported, so the preceding-token preference
	/// of <see cref="Touching"/> never applies.
	/// </remarks>
	AtOffset = 2,

	/// <summary>
	/// Locates the token that <see cref="Touching"/> finds or, when the offset touches none, the nearest token
	/// on its line.
	/// </summary>
	/// <remarks>
	/// A token that does not start with a token-start character is never the nearest. The distance counts
	/// the characters between the offset and the token, a tie takes the token before the offset, and a line
	/// with no token reports none.
	/// </remarks>
	Nearest = 3,
}
