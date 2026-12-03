using System.Text;

namespace Nickelony.Toolkit.NativeIcons;

/// <summary>
/// Sets a string value in the root dictionary of an XML property list and leaves every other byte of the text as it is.
/// </summary>
/// <remarks>
/// <para>
/// The writer scans the tags of the list with no XML parser, so comments, the document type, the indentation,
/// the order of the keys and the line terminators stay exactly as they were. It replaces the value of an existing
/// key in place, and inserts a new key as the last entry of the root dictionary with the indentation of the entries
/// before it.
/// </para>
/// <para>
/// A binary property list, a text that has no <c>plist</c> element
/// with a <c>dict</c> inside, and bytes that are not UTF-8 are refused with an <see cref="InvalidDataException"/>.
/// </para>
/// </remarks>
internal static class InfoPlistWriter
{
	private static readonly UTF8Encoding s_strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	/// <summary>Sets the value of a key of the root dictionary to a string.</summary>
	/// <returns>The new text, and whether it differs from <paramref name="plist"/>.</returns>
	/// <exception cref="InvalidDataException">
	/// The text is no XML property list with a dictionary at its root.
	/// </exception>
	internal static (string Text, bool Changed) SetString(string plist, string key, string value)
	{
		InfoPlistScan scan = Scan(plist);
		string element = $"<string>{Escape(value)}</string>";

		if (scan.Entries.FirstOrDefault(entry => entry.Key == key) is { Key: not null } existing)
		{
			return plist[existing.ValueStart..existing.ValueEnd] == element
				? (plist, false)
				: (string.Concat(plist.AsSpan(0, existing.ValueStart), element, plist.AsSpan(existing.ValueEnd)), true);
		}

		string lineTerminator = plist.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
		string indent = scan.Indent;
		string entries = $"{indent}<key>{Escape(key)}</key>{lineTerminator}{indent}{element}{lineTerminator}";

		if (scan.RootIsEmpty)
		{
			string expanded = $"<dict>{lineTerminator}{entries}</dict>";
			return (string.Concat(plist.AsSpan(0, scan.RootOpenStart), expanded, plist.AsSpan(scan.RootOpenEnd)), true);
		}

		int lineStart = plist.LastIndexOf('\n', scan.RootCloseStart) + 1;
		bool closesOwnLine = plist.AsSpan(lineStart, scan.RootCloseStart - lineStart).Trim().IsEmpty;

		return closesOwnLine
			? (string.Concat(plist.AsSpan(0, lineStart), entries, plist.AsSpan(lineStart)), true)
			: (
				string.Concat(str0: plist.AsSpan(0, scan.RootCloseStart), str1: lineTerminator, str2: entries, str3: plist.AsSpan(scan.RootCloseStart)),
				true
			);
	}

	/// <summary>
	/// Decodes the bytes of an XML property list, which the writer keeps byte for byte only when they are UTF-8.
	/// </summary>
	/// <param name="bytes">The content of the file behind its UTF-8 byte order mark, if it has one.</param>
	/// <exception cref="InvalidDataException">
	/// The bytes are no valid UTF-8, or the XML declaration names another encoding.
	/// </exception>
	internal static string DecodeUtf8(ReadOnlySpan<byte> bytes)
	{
		string text;

		try
		{
			text = s_strictUtf8.GetString(bytes);
		}
		catch (DecoderFallbackException exception)
		{
			throw new InvalidDataException("The property list is not valid UTF-8, and the writer edits no other encoding.", exception);
		}

		if (DeclaredEncoding(text) is { } encoding && !encoding.Equals("UTF-8", StringComparison.OrdinalIgnoreCase))
			throw new InvalidDataException($"The property list declares the encoding {encoding}, and the writer edits only UTF-8.");

		return text;
	}

	/// <summary>Tells whether the root dictionary has a key.</summary>
	/// <exception cref="InvalidDataException">
	/// The text is no XML property list with a dictionary at its root.
	/// </exception>
	internal static bool HasKey(string plist, string key) => Scan(plist).Entries.Any(entry => entry.Key == key);

	/// <summary>Reads the <c>encoding</c> pseudo-attribute of the XML declaration at the start of a text.</summary>
	/// <returns>
	/// The name, or <see langword="null"/> when the text has no declaration or the declaration names no encoding.
	/// </returns>
	private static string? DeclaredEncoding(string text)
	{
		if (!text.StartsWith("<?xml", StringComparison.Ordinal))
			return null;

		int end = text.IndexOf("?>", StringComparison.Ordinal);

		if (end < 0)
			return null;

		ReadOnlySpan<char> declaration = text.AsSpan(0, end);
		int keyword = declaration.IndexOf("encoding", StringComparison.Ordinal);

		if (keyword < 0)
			return null;

		ReadOnlySpan<char> rest = declaration[(keyword + "encoding".Length)..].TrimStart();

		if (rest.IsEmpty || rest[0] != '=')
			return null;

		rest = rest[1..].TrimStart();

		if (rest.IsEmpty || rest[0] is not ('"' or '\''))
			return null;

		int close = rest[1..].IndexOf(rest[0]);

		return close < 0 ? null : rest.Slice(1, close).ToString();
	}

	private static InfoPlistScan Scan(string text)
	{
		int position = 0;

		while (true)
		{
			if (!TryReadTag(text, ref position, out string name, out bool closing, selfClosing: out _, start: out _, end: out _))
				throw new InvalidDataException("The property list has no plist element.");

			if (name == "plist" && !closing)
				break;
		}

		if (
			!TryReadTag(
				text,
				ref position,
				name: out string rootName,
				closing: out bool rootClosing,
				selfClosing: out bool rootSelfClosing,
				start: out int rootStart,
				end: out int rootEnd
			)
			|| rootName != "dict"
			|| rootClosing
		)
		{
			throw new InvalidDataException("The property list has no dictionary at its root.");
		}

		if (rootSelfClosing)
			return new InfoPlistScan(Entries: [], RootOpenStart: rootStart, RootOpenEnd: rootEnd, RootCloseStart: -1, Indent: "\t");

		List<(string Key, int ValueStart, int ValueEnd)> entries = [];
		string indent = "\t";
		bool indentKnown = false;

		while (true)
		{
			if (
				!TryReadTag(text, ref position, out string name, out bool closing, out bool selfClosing, start: out int tagStart, end: out int tagEnd)
			)
			{
				throw new InvalidDataException("The root dictionary of the property list is not closed.");
			}

			if (closing && name == "dict")
				return new InfoPlistScan(entries, RootOpenStart: rootStart, RootOpenEnd: rootEnd, RootCloseStart: tagStart, indent);

			if (name != "key" || closing || selfClosing)
				throw new InvalidDataException("The root dictionary of the property list holds a value where a key belongs.");

			if (!indentKnown)
			{
				int lineStart = text.LastIndexOf('\n', tagStart) + 1;

				indent = text.AsSpan(lineStart, tagStart - lineStart).Trim().IsEmpty ? text[lineStart..tagStart] : indent;
				indentKnown = true;
			}

			int keyClose = text.IndexOf("</key>", tagEnd, StringComparison.Ordinal);

			if (keyClose < 0)
				throw new InvalidDataException("A key of the property list is not closed.");

			string key = Unescape(text[tagEnd..keyClose]);

			position = keyClose + "</key>".Length;

			if (
				!TryReadTag(
					text,
					ref position,
					name: out _,
					closing: out bool valueIsClosing,
					selfClosing: out bool valueSelfClosing,
					start: out int valueStart,
					end: out int valueEnd
				) || valueIsClosing
			)
			{
				throw new InvalidDataException("A key of the property list has no value.");
			}

			int depth = valueSelfClosing ? 0 : 1;

			while (depth > 0)
			{
				if (
					!TryReadTag(
						text,
						ref position,
						name: out _,
						closing: out bool valueClosing,
						selfClosing: out bool nestedSelfClosing,
						start: out _,
						end: out valueEnd
					)
				)
				{
					throw new InvalidDataException("A value of the property list is not closed.");
				}

				if (valueClosing)
					depth--;
				else if (!nestedSelfClosing)
					depth++;
			}

			entries.Add((key, valueStart, valueEnd));
		}
	}

	/// <summary>
	/// Finds the next element tag from a position, skipping text, comments, instructions and the document type.
	/// </summary>
	/// <returns><see langword="false"/> when the text holds no further tag.</returns>
	private static bool TryReadTag(string text, ref int position, out string name, out bool closing, out bool selfClosing, out int start, out int end)
	{
		name = string.Empty;
		closing = false;
		selfClosing = false;
		start = end = 0;

		while (true)
		{
			int open = text.IndexOf('<', position);

			if (open < 0)
				return false;

			if (SkipMarkup(text, open) is { } afterMarkup)
			{
				position = afterMarkup;
				continue;
			}

			int close = FindTagEnd(text, open);

			if (close < 0)
				throw new InvalidDataException("A tag of the property list is not closed.");

			closing = text[open + 1] == '/';
			selfClosing = text[close - 1] == '/';

			int nameStart = open + (closing ? 2 : 1);
			int nameEnd = nameStart;

			while (nameEnd < close && !char.IsWhiteSpace(text[nameEnd]) && text[nameEnd] != '/' && text[nameEnd] != '>')
				nameEnd++;

			name = text[nameStart..nameEnd];
			start = open;
			end = close + 1;
			position = end;

			return true;
		}
	}

	/// <summary>
	/// Returns the position behind a comment, an instruction, a CDATA section or a document type that starts
	/// at an index.
	/// </summary>
	/// <returns>The position, or <see langword="null"/> when an element tag starts there.</returns>
	private static int? SkipMarkup(string text, int open)
	{
		if (string.CompareOrdinal(strA: text, indexA: open, strB: "<!--", indexB: 0, length: 4) == 0)
			return EndAfter(text, "-->", open + 4);

		if (string.CompareOrdinal(strA: text, indexA: open, strB: "<?", indexB: 0, length: 2) == 0)
			return EndAfter(text, "?>", open + 2);

		if (string.CompareOrdinal(strA: text, indexA: open, strB: "<![CDATA[", indexB: 0, length: 9) == 0)
			return EndAfter(text, "]]>", open + 9);

		if (string.CompareOrdinal(strA: text, indexA: open, strB: "<!", indexB: 0, length: 2) != 0)
			return null;

		// A document type may hold a bracketed internal subset that contains '>' characters of its own.
		int depth = 0;

		for (int i = open + 2; i < text.Length; i++)
		{
			if (text[i] == '[')
				depth++;
			else if (text[i] == ']')
				depth--;
			else if (text[i] == '>' && depth <= 0)
				return i + 1;
		}

		throw new InvalidDataException("The document type of the property list is not closed.");
	}

	private static int EndAfter(string text, string terminator, int from)
	{
		int end = text.IndexOf(terminator, from, StringComparison.Ordinal);
		return end < 0 ? throw new InvalidDataException("A comment or instruction of the property list is not closed.") : end + terminator.Length;
	}

	/// <summary>
	/// Finds the <c>&gt;</c> that ends the tag starting at an index, past any quoted attribute value.
	/// </summary>
	private static int FindTagEnd(string text, int open)
	{
		char quote = '\0';

		for (int i = open + 1; i < text.Length; i++)
		{
			char current = text[i];

			if (quote != '\0')
				quote = current == quote ? '\0' : quote;
			else if (current is '"' or '\'')
				quote = current;
			else if (current == '>')
				return i;
		}

		return -1;
	}

	private static string Escape(string value)
	{
		return value
			.Replace("&", "&amp;", StringComparison.Ordinal)
			.Replace("<", "&lt;", StringComparison.Ordinal)
			.Replace(">", "&gt;", StringComparison.Ordinal);
	}

	private static string Unescape(string value)
	{
		return value
			.Replace("&lt;", "<", StringComparison.Ordinal)
			.Replace("&gt;", ">", StringComparison.Ordinal)
			.Replace("&quot;", "\"", StringComparison.Ordinal)
			.Replace("&apos;", "'", StringComparison.Ordinal)
			.Replace("&amp;", "&", StringComparison.Ordinal);
	}
}
