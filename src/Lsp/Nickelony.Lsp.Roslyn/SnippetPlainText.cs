using System.Text;

namespace Nickelony.Lsp.Roslyn;

/// <summary>Reduces a snippet of the protocol to the plain text it inserts, without its tab stops.</summary>
/// <remarks>
/// <para>
/// The Roslyn server writes a tab stop as <c>$0</c>, <c>$1</c>, <c>${1}</c> or <c>${1:default}</c>,
/// and escapes <c>$</c>, <c>}</c> and the backslash with a backslash. A tab stop takes its default text, which is empty
/// for the forms without one, and an escaped character takes its own value. A construct outside that subset keeps
/// its text.
/// </para>
/// <para>
/// The language packages reach no snippet expander, so this reduction stays small: it serves the one edit
/// that the Roslyn server writes.
/// </para>
/// </remarks>
internal static class SnippetPlainText
{
	/// <summary>Reduces a snippet.</summary>
	/// <param name="snippet">The snippet text.</param>
	/// <returns>The text the snippet inserts, without tab stops.</returns>
	internal static string Reduce(string snippet)
	{
		if (snippet.IndexOf('$') < 0 && snippet.IndexOf('\\') < 0)
			return snippet;

		var builder = new StringBuilder(snippet.Length);
		int index = 0;

		while (index < snippet.Length)
		{
			char current = snippet[index];

			if (current == '\\' && index + 1 < snippet.Length && snippet[index + 1] is '$' or '}' or '\\')
			{
				builder.Append(snippet[index + 1]);
				index += 2;
			}
			else if (current == '$' && TryReadTabStop(snippet, start: index, out string defaultText, out int length))
			{
				builder.Append(defaultText);
				index += length;
			}
			else
			{
				builder.Append(current);
				index++;
			}
		}

		return builder.ToString();
	}

	private static bool TryReadTabStop(string snippet, int start, out string defaultText, out int length)
	{
		defaultText = string.Empty;
		length = 0;

		int index = start + 1;

		if (index < snippet.Length && char.IsAsciiDigit(snippet[index]))
		{
			while (index < snippet.Length && char.IsAsciiDigit(snippet[index]))
				index++;

			length = index - start;
			return true;
		}

		if (index >= snippet.Length || snippet[index] != '{')
			return false;

		index++;

		int digitsStart = index;

		while (index < snippet.Length && char.IsAsciiDigit(snippet[index]))
			index++;

		if (index == digitsStart || index >= snippet.Length)
			return false;

		if (snippet[index] == '}')
		{
			length = index + 1 - start;
			return true;
		}

		if (snippet[index] != ':')
			return false;

		index++;

		var text = new StringBuilder();

		while (index < snippet.Length && snippet[index] != '}')
		{
			if (snippet[index] == '\\' && index + 1 < snippet.Length)
				index++;

			text.Append(snippet[index]);
			index++;
		}

		if (index >= snippet.Length)
			return false;

		defaultText = text.ToString();
		length = index + 1 - start;

		return true;
	}
}
