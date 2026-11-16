namespace Nickelony.CodeKit.TextMate;

/// <summary>The optional font traits of a parsed theme rule.</summary>
/// <remarks>
/// A <see langword="null"/> trait means the rule did not set it, so the resolved style keeps the value it inherited
/// from a shallower scope push or from the theme defaults. A present <c>fontStyle</c> value sets every trait together,
/// so a parsed value is either entirely <see langword="null"/> or fully populated.
/// </remarks>
internal readonly record struct TextMateFontTraits(bool? Bold, bool? Italic, bool? Underline, bool? Strikethrough);
