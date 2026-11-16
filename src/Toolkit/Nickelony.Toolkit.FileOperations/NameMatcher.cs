using System.Text;

namespace Nickelony.Toolkit.FileOperations;

/// <summary>
/// A file name pattern of a nesting rule: literal text, <c>*</c> and the capture, matched against a name.
/// </summary>
/// <remarks>
/// A parent pattern reads its one <c>*</c> as the capture. A child pattern reads <c>${capture}</c>
/// as the capture and each <c>*</c> as any text. The capture matches at least one character, and the first match found
/// with the shortest capture wins.
/// </remarks>
internal sealed class NameMatcher
{
	private const string CaptureToken = "${capture}";

	private readonly Token[] _tokens;

	private readonly string _prefix;
	private readonly string _suffix;

	private NameMatcher(Token[] tokens)
	{
		_tokens = tokens;

		// A pattern of one literal has a prefix and no suffix, so the two never overlap in the name.
		_prefix = tokens is [{ Kind: TokenKind.Literal } first, ..] ? first.Text : string.Empty;
		_suffix = tokens is [_, .., { Kind: TokenKind.Literal } last] ? last.Text : string.Empty;

		HasCapture = tokens.Any(token => token.Kind == TokenKind.Capture);
		HasWildcard = tokens.Any(token => token.Kind == TokenKind.Any);
	}

	/// <summary>Whether the pattern holds the capture.</summary>
	internal bool HasCapture { get; }

	/// <summary>Whether the pattern holds a <c>*</c> that is no capture, so it names more than one text.</summary>
	internal bool HasWildcard { get; }

	/// <summary>Reads a parent pattern, whose one <c>*</c> is the capture.</summary>
	/// <exception cref="ArgumentException">
	/// The text is empty, holds more than one <c>*</c>, or holds <c>${capture}</c>.
	/// </exception>
	internal static NameMatcher ParseParent(string text)
	{
		if (text.Length == 0 || text.Contains(CaptureToken, StringComparison.Ordinal) || text.Count(character => character == '*') > 1)
		{
			throw new ArgumentException(
				$"\"{text}\" is no parent pattern: it is a file name with at most one * and no {CaptureToken}.",
				nameof(text)
			);
		}

		int star = text.IndexOf('*', StringComparison.Ordinal);

		if (star < 0)
			return new NameMatcher([new Token(TokenKind.Literal, text)]);

		List<Token> tokens = [];

		AddLiteral(tokens, text[..star]);
		tokens.Add(new Token(TokenKind.Capture, string.Empty));
		AddLiteral(tokens, text[(star + 1)..]);

		return new NameMatcher([.. tokens]);
	}

	/// <summary>
	/// Reads a child pattern, whose <c>${capture}</c> is the capture of its parent and whose <c>*</c> is any text.
	/// </summary>
	/// <exception cref="ArgumentException">The text is empty or holds <c>${capture}</c> more than once.</exception>
	internal static NameMatcher ParseChild(string text)
	{
		int first = text.IndexOf(CaptureToken, StringComparison.Ordinal);

		if (text.Length == 0 || (first >= 0 && text.IndexOf(CaptureToken, first + CaptureToken.Length, StringComparison.Ordinal) >= 0))
			throw new ArgumentException($"\"{text}\" is no child pattern: it is a file name with at most one {CaptureToken}.", nameof(text));

		List<Token> tokens = [];

		if (first < 0)
		{
			AddWithWildcards(tokens, text);
			return new NameMatcher([.. tokens]);
		}

		AddWithWildcards(tokens, text[..first]);
		tokens.Add(new Token(TokenKind.Capture, string.Empty));
		AddWithWildcards(tokens, text[(first + CaptureToken.Length)..]);

		return new NameMatcher([.. tokens]);
	}

	/// <summary>Matches a name.</summary>
	/// <param name="name">The file name.</param>
	/// <param name="comparison">How letter case compares.</param>
	/// <param name="capture">The text the capture matched, or <see langword="null"/> when the pattern has none.</param>
	internal bool TryMatch(string name, StringComparison comparison, out string? capture)
	{
		capture = null;

		if (name.Length < _prefix.Length + _suffix.Length)
			return false;

		if (!name.StartsWith(_prefix, comparison) || !name.EndsWith(_suffix, comparison))
			return false;

		(int Start, int Length)? matched = null;

		if (!TryMatchFrom(token: 0, name, at: 0, comparison, capture: ref matched))
			return false;

		capture = matched is { } span ? name.Substring(span.Start, span.Length) : null;
		return true;
	}

	/// <summary>Writes the name the pattern gives for a capture.</summary>
	/// <param name="capture">The text for the capture, or <see langword="null"/> for a pattern without one.</param>
	/// <returns>
	/// The name, or <see langword="null"/> when the pattern holds a <c>*</c>, which names no single text.
	/// </returns>
	internal string? Substitute(string? capture)
	{
		if (HasWildcard)
			return null;

		StringBuilder builder = new();

		foreach (Token token in _tokens)
			builder.Append(token.Kind == TokenKind.Capture ? capture : token.Text);

		return builder.ToString();
	}

	private static void AddLiteral(List<Token> tokens, string text)
	{
		if (text.Length > 0)
			tokens.Add(new Token(TokenKind.Literal, text));
	}

	private static void AddWithWildcards(List<Token> tokens, string text) => tokens.AddRange(Split(text));

	private static IEnumerable<Token> Split(string text)
	{
		string[] parts = text.Split('*');

		for (int index = 0; index < parts.Length; index++)
		{
			if (index > 0)
				yield return new Token(TokenKind.Any, string.Empty);

			if (parts[index].Length > 0)
				yield return new Token(TokenKind.Literal, parts[index]);
		}
	}

	private bool TryMatchFrom(int token, string name, int at, StringComparison comparison, ref (int Start, int Length)? capture)
	{
		if (token == _tokens.Length)
			return at == name.Length;

		Token current = _tokens[token];

		if (current.Kind == TokenKind.Literal)
		{
			return at + current.Text.Length <= name.Length
				&& name.AsSpan(at, current.Text.Length).Equals(current.Text, comparison)
				&& TryMatchFrom(token: token + 1, name, at: at + current.Text.Length, comparison, ref capture);
		}

		for (int length = current.Kind == TokenKind.Capture ? 1 : 0; at + length <= name.Length; length++)
		{
			if (current.Kind == TokenKind.Capture)
				capture = (at, length);

			if (TryMatchFrom(token: token + 1, name, at: at + length, comparison, ref capture))
				return true;
		}

		return false;
	}

	private enum TokenKind
	{
		Literal,
		Any,
		Capture,
	}

	private readonly record struct Token(TokenKind Kind, string Text);
}
