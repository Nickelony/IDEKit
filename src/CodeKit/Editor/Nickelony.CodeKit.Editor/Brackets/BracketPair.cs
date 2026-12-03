namespace Nickelony.CodeKit.Editor.Brackets;

/// <summary>Names the opening and the closing character of one kind of bracket.</summary>
/// <param name="Open">The opening character.</param>
/// <param name="Close">The closing character, which differs from <paramref name="Open"/>.</param>
public readonly record struct BracketPair(char Open, char Close)
{
	/// <summary>The round brackets <c>(</c> and <c>)</c>.</summary>
	public static BracketPair Parentheses { get; } = new('(', ')');

	/// <summary>The square brackets <c>[</c> and <c>]</c>.</summary>
	public static BracketPair SquareBrackets { get; } = new('[', ']');

	/// <summary>The curly brackets <c>{</c> and <c>}</c>.</summary>
	public static BracketPair Braces { get; } = new('{', '}');
}
