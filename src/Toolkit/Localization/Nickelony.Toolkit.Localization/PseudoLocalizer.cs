using System.Text;

namespace Nickelony.Toolkit.Localization;

/// <summary>
/// Turns a string into a pseudo-language one, so a test or a developer sees what a longer,
/// accented translation does to a layout.
/// </summary>
/// <remarks>
/// Each letter that has an accented look-alike becomes it, the text grows by about a third with padding characters,
/// and brackets mark both ends so a clipped string shows. A placeholder (<c>{0}</c>, <c>{name:N1}</c>) and an escaped
/// brace stay as written, so the result still fills.
/// </remarks>
public static class PseudoLocalizer
{
	private const string Plain = "AEIOUYaeiouycnsz";
	private const string Accented = "ÀÉÎÕÛÝàéîõûýçñšž";

	/// <summary>Converts one string.</summary>
	/// <param name="text">The source string.</param>
	/// <returns>The pseudo-language string, which is longer than the source unless the source is empty.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
	public static string Convert(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		if (text.Length == 0)
			return text;

		StringBuilder result = new StringBuilder(text.Length * 2).Append('[');
		int letters = 0;

		for (int i = 0; i < text.Length; i++)
		{
			char c = text[i];

			if (c == '{' && i + 1 < text.Length && text[i + 1] == '{')
			{
				result.Append("{{");
				i++;
			}
			else if (c == '{')
			{
				int end = text.IndexOf('}', i);
				int stop = end < 0 ? text.Length - 1 : end;

				result.Append(text, i, stop - i + 1);
				i = stop;
			}
			else
			{
				int index = Plain.IndexOf(c, StringComparison.Ordinal);

				result.Append(index < 0 ? c : Accented[index]);

				if (char.IsLetter(c))
					letters++;
			}
		}

		result.Append(' ').Append('!', Math.Max(2, letters / 3)).Append(']');

		return result.ToString();
	}
}
