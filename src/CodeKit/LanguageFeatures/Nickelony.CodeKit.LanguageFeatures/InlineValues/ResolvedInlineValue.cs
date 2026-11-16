using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.InlineValues;

/// <summary>
/// Holds the text an editor draws for an inline value, once the debugger answered what the value holds.
/// </summary>
/// <param name="Range">The span of the source the value describes, in the text the values were asked for.</param>
/// <param name="Text">The text to draw, such as <c>total = 3</c>.</param>
public readonly record struct ResolvedInlineValue(TextRange Range, string Text);
