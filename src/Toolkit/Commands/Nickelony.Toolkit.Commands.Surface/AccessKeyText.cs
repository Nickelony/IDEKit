using System.Text;

namespace Nickelony.Toolkit.Commands.Surface;

internal static class AccessKeyText
{
	// WPF and Avalonia both read an underscore as the mark of an access key and a double underscore as a literal one.
	internal static string Mark(string title, char? accessKey)
	{
		int markAt = accessKey is { } key ? title.IndexOf(key, StringComparison.OrdinalIgnoreCase) : -1;
		var text = new StringBuilder(title.Length + 2);

		for (int index = 0; index < title.Length; index++)
		{
			if (index == markAt)
				text.Append('_');

			text.Append(title[index]);

			if (title[index] == '_')
				text.Append('_');
		}

		return text.ToString();
	}
}
