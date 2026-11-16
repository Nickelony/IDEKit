namespace Nickelony.CodeKit.TextMate;

/// <summary>Describes the visual style associated with one or more TextMate scopes.</summary>
/// <remarks>
/// Instances are commonly produced by deserializing host theme data, so the property names and values
/// form a serialized contract that should be kept stable. Deserializers should match property names case-insensitively
/// so that VS Code-style lower-camel names (for example <c>scope</c>, <c>foreground</c>, and <c>fontStyle</c>)
/// resolve to these properties. Only the foreground color and the font traits are applied; a background color
/// is not part of this shape and is ignored.
/// </remarks>
public sealed record TextMateTokenThemeRule
{
	/// <summary>The TextMate scope selector or comma-separated selectors matched by the rule.</summary>
	/// <remarks>
	/// <para>
	/// A <see langword="null"/> scope from deserialized data, or one that is blank or whitespace-only once its leading
	/// and trailing commas are trimmed (for example <c>,</c>), makes the rule a theme defaults rule whose values apply
	/// to every token. VS Code theme files carry their base foreground and font style this way.
	/// </para>
	/// <para>
	/// A selector that uses an injection
	/// operator or misplaces a child combinator never matches and is reported through the resolver's logger.
	/// The <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/TextMateGuide.md#selectors">TextMate guide</see>
	/// owns the matching rules.
	/// </para>
	/// </remarks>
	public string? Scope { get; init; } = string.Empty;

	/// <summary>
	/// The foreground color of the rule as a color string; an empty value leaves the foreground unchanged.
	/// </summary>
	/// <remarks>
	/// The recognized forms are the six-digit <c>#RRGGBB</c>,
	/// the three-digit <c>#RGB</c>, the eight-digit <c>#RRGGBBAA</c>, and the four-digit <c>#RGBA</c>.
	/// The alpha component comes last, as TextMate and VS Code theme data spell it, so a value that means
	/// <c>#AARRGGBB</c> or <c>#ARGB</c> is not read that way. A color name or any other value is invalid, ignored,
	/// and reported through the resolver's logger.
	/// </remarks>
	public string Foreground { get; init; } = string.Empty;

	/// <summary>
	/// The space-separated font traits of the rule, or <see langword="null"/> to leave inherited traits unchanged.
	/// </summary>
	/// <remarks>
	/// The value maps to the <c>fontStyle</c> field of TextMate and VS Code theme data.
	/// Any present value is an explicit reset first: an empty string clears bold, italic, underline, and strikethrough,
	/// and the recognized trait names then enable individual traits.
	/// Recognized values are case-sensitive: <c>bold</c>, <c>italic</c>, <c>underline</c>, <c>strikethrough</c>;
	/// the non-standard <c>none</c> keyword is another spelling of the reset. Unrecognized values are ignored
	/// and reported through the resolver's logger.
	/// </remarks>
	public string? FontStyle { get; init; }
}
