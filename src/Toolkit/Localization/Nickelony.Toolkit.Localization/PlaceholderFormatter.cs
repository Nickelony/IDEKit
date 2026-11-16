using System.Globalization;
using System.Text;

namespace Nickelony.Toolkit.Localization;

/// <summary>Fills the placeholders of a translated string, and never throws on a string it cannot fill.</summary>
/// <remarks>
/// A placeholder is <c>{name}</c> or <c>{0}</c>, optionally followed by a format after a colon,
/// such as <c>{size:N1}</c>. A doubled brace stands for one brace. A placeholder with no argument, a brace that closes
/// nothing and a format the value rejects stay in the text as written, and each is reported through the callback,
/// because a translator can write any of them and the application must still show the string.
/// </remarks>
internal static class PlaceholderFormatter
{
	/// <summary>Fills the placeholders of a pattern.</summary>
	/// <param name="pattern">The translated string.</param>
	/// <param name="positional">The arguments that <c>{0}</c> and the next numbers name.</param>
	/// <param name="named">
	/// The arguments that a name names, compared ignoring case; <see langword="null"/> for none.
	/// </param>
	/// <param name="culture">The culture that formats numbers and dates.</param>
	/// <param name="reportProblem">Receives a sentence for each placeholder that stayed unfilled.</param>
	/// <returns>The text with every placeholder it could fill filled.</returns>
	internal static string Format(
		string pattern,
		IReadOnlyList<object?> positional,
		IReadOnlyDictionary<string, object?>? named,
		IFormatProvider culture,
		Action<string> reportProblem
	)
	{
		if (pattern.IndexOf('{', StringComparison.Ordinal) < 0 && pattern.IndexOf('}', StringComparison.Ordinal) < 0)
			return pattern;

		var result = new StringBuilder(pattern.Length + 16);

		for (int i = 0; i < pattern.Length; i++)
		{
			char c = pattern[i];

			if (c == '{' && i + 1 < pattern.Length && pattern[i + 1] == '{')
			{
				result.Append('{');
				i++;
			}
			else if (c == '}' && i + 1 < pattern.Length && pattern[i + 1] == '}')
			{
				result.Append('}');
				i++;
			}
			else if (c == '{')
			{
				int end = pattern.IndexOf('}', i + 1);

				if (end < 0)
				{
					reportProblem($"The placeholder at {i} has no closing brace.");
					result.Append(pattern, i, pattern.Length - i);

					break;
				}

				AppendPlaceholder(result, body: pattern.Substring(i + 1, end - i - 1), positional, named, culture, reportProblem);
				i = end;
			}
			else
			{
				result.Append(c);
			}
		}

		return result.ToString();
	}

	private static void AppendPlaceholder(
		StringBuilder result,
		string body,
		IReadOnlyList<object?> positional,
		IReadOnlyDictionary<string, object?>? named,
		IFormatProvider culture,
		Action<string> reportProblem
	)
	{
		int colon = body.IndexOf(':', StringComparison.Ordinal);
		string name = (colon < 0 ? body : body[..colon]).Trim();
		string? format = colon < 0 ? null : body[(colon + 1)..];

		if (!TryFindArgument(name, positional, named, out object? value))
		{
			reportProblem($"The placeholder '{{{name}}}' has no argument.");
			result.Append('{').Append(body).Append('}');

			return;
		}

		try
		{
			result.Append(value is IFormattable formattable ? formattable.ToString(format, culture) : Convert.ToString(value, culture));
		}
		catch (FormatException)
		{
			reportProblem($"The format '{format}' of the placeholder '{{{name}}}' does not fit its argument.");
			result.Append('{').Append(body).Append('}');
		}
	}

	private static bool TryFindArgument(
		string name,
		IReadOnlyList<object?> positional,
		IReadOnlyDictionary<string, object?>? named,
		out object? value
	)
	{
		if (name.Length > 0 && int.TryParse(s: name, style: NumberStyles.None, provider: CultureInfo.InvariantCulture, result: out int index))
		{
			value = index < positional.Count ? positional[index] : null;
			return index < positional.Count;
		}

		if (named is not null)
		{
			foreach (KeyValuePair<string, object?> pair in named)
			{
				if (string.Equals(pair.Key, name, StringComparison.OrdinalIgnoreCase))
				{
					value = pair.Value;
					return true;
				}
			}
		}

		value = null;

		return false;
	}
}
