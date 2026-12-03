using System.Text;
using System.Text.RegularExpressions;
using Nickelony.Toolkit.Subprocess;

namespace Nickelony.Toolkit.NativeIcons.Platform;

/// <summary>Finds the MIME type of a file and the names of the icons that the desktop shows for the type.</summary>
/// <remarks>
/// <para>
/// The type comes from the glob patterns of the shared MIME database (<c>globs2</c>), where a literal name
/// beats a pattern, and otherwise the highest weight and then the longest pattern wins. A name that no pattern matches
/// goes to <c>xdg-mime query filetype</c>, which also reads the magic numbers of the database, and then to a look
/// at the content: an empty file, an ELF binary, a script with a <c>#!</c> line, and text.
/// </para>
/// <para>
/// The icon names of a type are the name from the <c>icons</c> file of the database
/// when it has one, the type with its slash written as a dash, and the generic icon from <c>generic-icons</c>,
/// or the <c>-x-generic</c> icon of the media type when there is none.
/// </para>
/// </remarks>
internal sealed class MimeTypeResolver(IReadOnlyList<string> mimeFolders, IProcessRunner runner)
{
	private const string DirectoryType = "inode/directory";

	private const int SniffLength = 512;
	private const int DefaultWeight = 50;

	private readonly Lazy<List<GlobRule>> _rules = new(() => LoadRules(mimeFolders));

	private readonly Lazy<Dictionary<string, string>> _icons = new(() => LoadPairs(mimeFolders, "icons"));
	private readonly Lazy<Dictionary<string, string>> _genericIcons = new(() => LoadPairs(mimeFolders, "generic-icons"));

	/// <summary>Finds the MIME type of an existing file or folder.</summary>
	/// <returns>The type, which is <c>application/octet-stream</c> when nothing identifies the file.</returns>
	internal string Resolve(string path)
	{
		if (Directory.Exists(path))
			return DirectoryType;

		return MatchName(Path.GetFileName(path)) ?? AskTool(path) ?? Sniff(path);
	}

	/// <summary>Lists the icon names for a MIME type, most specific first.</summary>
	internal IReadOnlyList<string> IconNamesOf(string mimeType)
	{
		List<string> names = [];

		if (_icons.Value.TryGetValue(mimeType, out string? declared))
			names.Add(declared);

		names.Add(mimeType.Replace('/', '-'));

		if (_genericIcons.Value.TryGetValue(mimeType, out string? generic))
			names.Add(generic);
		else if (mimeType == DirectoryType)
			names.Add("folder");
		else if (mimeType.IndexOf('/') is var slash and > 0)
			names.Add($"{mimeType[..slash]}-x-generic");

		return [.. names.Distinct(StringComparer.Ordinal)];
	}

	private string? MatchName(string name)
	{
		if (name.Length == 0)
			return null;

		GlobRule? best = null;
		bool bestIsLiteral = false;

		foreach (GlobRule rule in _rules.Value)
		{
			if (!rule.Matches(name))
				continue;

			bool literal = rule.IsLiteral;

			if (best is null || (literal && !bestIsLiteral) || (literal == bestIsLiteral && Outranks(rule, best)))
			{
				best = rule;
				bestIsLiteral = literal;
			}
		}

		return best?.MimeType;
	}

	private static bool Outranks(GlobRule candidate, GlobRule current) =>
		candidate.Weight > current.Weight || (candidate.Weight == current.Weight && candidate.Pattern.Length > current.Pattern.Length);

	private string? AskTool(string path)
	{
		string? type = DesktopToolRunner.RunForOutput(runner, "xdg-mime", "query", "filetype", path);
		return type is not null && type.Contains('/', StringComparison.Ordinal) && !type.Any(char.IsWhiteSpace) ? type : null;
	}

	private static string Sniff(string path)
	{
		byte[] head = new byte[SniffLength];
		int read;

		try
		{
			using FileStream stream = File.OpenRead(path);
			read = stream.Read(head, 0, head.Length);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// A file that cannot be read cannot be told from its content, so it takes the type of any binary file.
			return "application/octet-stream";
		}

		ReadOnlySpan<byte> content = head.AsSpan(0, read);

		if (content.IsEmpty)
			return "application/x-zerosize";

		if (content.StartsWith("\u007FELF"u8))
			return "application/x-executable";

		if (content.StartsWith("#!"u8))
			return "application/x-shellscript";

		return LooksLikeText(content) ? "text/plain" : "application/octet-stream";
	}

	private static bool LooksLikeText(ReadOnlySpan<byte> content)
	{
		foreach (byte value in content)
		{
			if (value is < 0x20 and not (byte)'\t' and not (byte)'\n' and not (byte)'\r' and not 0x0C and not 0x1B)
				return false;
		}

		try
		{
			// A cut multi-byte character at the end of the look must not make the text binary.
			_ = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetCharCount(
				content[..TrimIncompleteTail(content)]
			);

			return true;
		}
		catch (DecoderFallbackException)
		{
			return false;
		}
	}

	/// <summary>
	/// Returns the length of the content without a multi-byte character that the look cut off at its end.
	/// </summary>
	private static int TrimIncompleteTail(ReadOnlySpan<byte> content)
	{
		for (int back = 1; back <= Math.Min(3, content.Length); back++)
		{
			byte value = content[^back];

			if ((value & 0x80) == 0)
				break;

			if ((value & 0xC0) == 0x80)
				continue;

			int expected =
				value >= 0xF0 ? 4
				: value >= 0xE0 ? 3
				: 2;

			return back < expected ? content.Length - back : content.Length;
		}

		return content.Length;
	}

	private static List<GlobRule> LoadRules(IReadOnlyList<string> folders)
	{
		List<GlobRule> rules = [];

		foreach (string folder in folders)
		{
			string path = Path.Combine(folder, "globs2");

			if (!File.Exists(path))
				continue;

			try
			{
				foreach (string line in File.ReadLines(path))
				{
					string[] parts = line.Split(':');

					if (line.StartsWith('#') || parts.Length < 3 || !int.TryParse(parts[0], out int weight))
						continue;

					bool caseSensitive = parts.Length > 3 && parts[3].Split(',').Contains("cs");

					rules.Add(new GlobRule(weight, mimeType: parts[1], pattern: parts[2], caseSensitive));
				}
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
			{
				// A database file that cannot be read adds no patterns, and the folders after it still count.
			}
		}

		return rules;
	}

	private static Dictionary<string, string> LoadPairs(IReadOnlyList<string> folders, string fileName)
	{
		Dictionary<string, string> pairs = new(StringComparer.Ordinal);

		foreach (string folder in folders)
		{
			string path = Path.Combine(folder, fileName);

			if (!File.Exists(path))
				continue;

			try
			{
				foreach (string line in File.ReadLines(path))
				{
					int colon = line.IndexOf(':', StringComparison.Ordinal);

					if (colon > 0 && line[0] != '#')
						_ = pairs.TryAdd(line[..colon], line[(colon + 1)..].Trim());
				}
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
			{
				// A database file that cannot be read adds no pairs, and the folders after it still count.
			}
		}

		return pairs;
	}

	private sealed class GlobRule(int weight, string mimeType, string pattern, bool caseSensitive)
	{
		private readonly Lazy<Regex?> _regex = new(() =>
			IsLiteralPattern(pattern) || SuffixOnly(pattern)
				? null
				: new Regex(ToRegex(pattern), caseSensitive ? RegexOptions.CultureInvariant : RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)
		);

		internal int Weight { get; } = weight > 0 ? weight : DefaultWeight;

		internal string MimeType { get; } = mimeType;

		internal string Pattern { get; } = pattern;

		internal bool IsLiteral { get; } = IsLiteralPattern(pattern);

		internal bool Matches(string name)
		{
			StringComparison comparison = caseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

			if (IsLiteral)
				return string.Equals(name, Pattern, comparison);

			if (SuffixOnly(Pattern))
				return name.Length >= Pattern.Length - 1 && name.EndsWith(Pattern[1..], comparison);

			return _regex.Value?.IsMatch(name) ?? false;
		}

		private static bool IsLiteralPattern(string pattern) => pattern.IndexOfAny(['*', '?', '[']) < 0;

		private static bool SuffixOnly(string pattern) => pattern.Length > 1 && pattern[0] == '*' && pattern.IndexOfAny(['*', '?', '['], 1) < 0;

		private static string ToRegex(string pattern)
		{
			StringBuilder builder = new("^");

			for (int i = 0; i < pattern.Length; i++)
			{
				char c = pattern[i];

				if (c == '*')
				{
					builder.Append(".*");
				}
				else if (c == '?')
				{
					builder.Append('.');
				}
				else if (c == '[' && pattern.IndexOf(']', i + 1) is var close && close > i)
				{
					builder.Append(pattern, i, close - i + 1);
					i = close;
				}
				else
				{
					builder.Append(Regex.Escape(c.ToString()));
				}
			}

			return builder.Append('$').ToString();
		}
	}
}
