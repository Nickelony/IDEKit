using System.Text;

namespace Nickelony.CodeKit.Chat;

/// <summary>
/// Splits a Markdown text that arrives in chunks into blocks, so a view renders each block once and only the last
/// one again.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// A block closes only when a later line proves it ended: a blank line followed by a line that starts a new block,
/// the line that opens a fenced code block, or the closing fence of the code block. A closed block never changes,
/// so a view renders it once.
/// </description>
/// </item>
/// <item>
/// <description>
/// The open block holds the lines that arrived since, including a last line that has no terminator yet, and it changes
/// with every chunk.
/// </description>
/// </item>
/// <item>
/// <description>
/// A line that is indented by two spaces or a tab continues the block before it even after a blank line,
/// and so does a list item after a blank line in a block that is a list, so a loose list and the continuation
/// of an item stay in one block.
/// </description>
/// </item>
/// <item>
/// <description>
/// Appending the same text in any chunking gives the same blocks, and a line is classified once it is decided,
/// so the cost of a chunk follows the length of the chunk and not the length of the text or of the line.
/// </description>
/// </item>
/// <item>
/// <description>
/// A code fence ends the text block before it, even inside a list item, and the list goes on in the block
/// after the code. The code loses the indentation of its opening fence, as CommonMark says, so the code of a fence
/// that stands under a list item starts at its own indentation.
/// </description>
/// </item>
/// <item>
/// <description>
/// The text is not validated as Markdown, and an unterminated code fence keeps the rest of the text
/// as code until the message completes. The class belongs to one thread.
/// </description>
/// </item>
/// <item>
/// <description>
/// A block renders alone, so a footnote or a link reference that a later block defines does not resolve in the block
/// that uses it. <see cref="HasDefinitions"/> says that the text defines one, and a view then renders the whole text
/// as one document after the message completes.
/// </description>
/// </item>
/// <item>
/// <description>
/// The transcript owns the instance of a message and feeds it with the text of the message, so a host reads the
/// blocks and never writes them.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class StreamedMarkdown
{
	private readonly List<StreamedMarkdownBlock> _closed = [];

	private readonly StringBuilder _partialLine = new();
	private readonly StringBuilder _lines = new();

	private BlockKind _state;
	private bool _blockIsList;
	private int _heldBlankLines;
	private char _fenceCharacter;

	private int _fenceLength;
	private int _fenceIndent;

	// How many line terminators end the lines of an open code block, which the text of the block does not show while no line is arriving.
	private int _codeTrailingTerminators;

	private string? _language;

	// Whether the answer for the line that is still arriving cannot change anymore.
	private bool _isPartialLineDecided;

	private StreamedMarkdownBlock? _openBlock;
	private bool _isOpenBlockCurrent;

	internal StreamedMarkdown() { }

	/// <summary>The blocks that ended, in order.</summary>
	/// <remarks>
	/// A closed block never changes after it joined this list.
	/// </remarks>
	public IReadOnlyList<StreamedMarkdownBlock> ClosedBlocks => _closed;

	/// <summary>
	/// The block that grows with the next chunk, or <see langword="null"/> when no text has arrived since the last
	/// block closed.
	/// </summary>
	/// <remarks>
	/// Reading the block copies its text, so a read costs the length of the open block. The copy is kept
	/// until the next chunk, which makes every further read of an unchanged block free.
	/// </remarks>
	public StreamedMarkdownBlock? OpenBlock
	{
		get
		{
			if (!_isOpenBlockCurrent)
			{
				_openBlock = BuildOpenBlock();
				_isOpenBlockCurrent = true;
			}

			return _openBlock;
		}
	}

	/// <summary>What the open block holds, or <see langword="null"/> when <see cref="OpenBlock"/> is.</summary>
	/// <remarks>
	/// Reading it copies nothing, so a view that follows a long open code block asks it before it reads any text.
	/// </remarks>
	public StreamedMarkdownBlockKind? OpenBlockKind =>
		_state switch
		{
			BlockKind.Code => StreamedMarkdownBlockKind.Code,
			BlockKind.Text => StreamedMarkdownBlockKind.Text,
			_ => _partialLine.Length == 0 ? null : StreamedMarkdownBlockKind.Text,
		};

	/// <summary>
	/// The number of characters in the text of the open block, which is zero when <see cref="OpenBlock"/>
	/// is <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// The length of an open code block costs no copy. While a code block stays open its text only grows at the end,
	/// so a view that shows the first n characters reads the rest with <see cref="GetOpenBlockText"/>.
	/// </remarks>
	public int OpenBlockLength
	{
		get
		{
			if (_state != BlockKind.Code)
				return OpenBlock?.Text.Length ?? 0;

			return _partialLine.Length == 0 ? _lines.Length - _codeTrailingTerminators : _lines.Length + _partialLine.Length - CountFenceIndent();
		}
	}

	/// <summary>Whether the text ended, which is when its message left the streaming state.</summary>
	public bool IsComplete { get; private set; }

	/// <summary>
	/// Whether a line outside a code block starts a link reference definition or a footnote definition,
	/// which only resolves when the text that uses it renders in the same document.
	/// </summary>
	/// <remarks>
	/// The answer can turn <see langword="true"/> while the text arrives, and never goes back. A line that only looks
	/// like a definition, such as one that continues a paragraph, counts too, because rendering the whole text
	/// as one document is harmless.
	/// </remarks>
	public bool HasDefinitions { get; private set; }

	/// <summary>
	/// The number of characters the splitter has examined: each appended character once, and every character
	/// a classification or a finished line looks at again.
	/// </summary>
	internal long InspectedCharacterCount { get; private set; }

	/// <summary>Adds the next chunk of the text.</summary>
	/// <param name="chunk">
	/// The chunk, which may end anywhere, even between the two characters of a line terminator.
	/// </param>
	/// <exception cref="InvalidOperationException"><see cref="Complete"/> ended the text.</exception>
	internal void Append(string chunk)
	{
		if (IsComplete)
			throw new InvalidOperationException("The text is complete, so it takes no more chunks.");

		_isOpenBlockCurrent = false;

		foreach (char character in chunk)
		{
			InspectedCharacterCount++;

			if (character == '\r')
				continue;

			if (character != '\n')
			{
				_partialLine.Append(character);

				// The first characters of the line after a blank line say whether it starts a new block, so the block before it closes now
				// and not when the line ends, which for a paragraph is when the paragraph ends. A line that is decided stays decided as it grows.
				if (_state == BlockKind.Text && _heldBlankLines > 0 && !_isPartialLineDecided && !char.IsWhiteSpace(character))
					DecidePartialLine();

				continue;
			}

			string line = _partialLine.ToString();

			_partialLine.Clear();
			_isPartialLineDecided = false;

			ProcessLine(line);
		}
	}

	/// <summary>Copies the text of the open block from a position to its end.</summary>
	/// <param name="start">The number of characters of the text that the caller holds already.</param>
	/// <returns>
	/// The characters from <paramref name="start"/> on, which are none when <paramref name="start"/>
	/// reaches <see cref="OpenBlockLength"/>.
	/// </returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="start"/> is negative.</exception>
	/// <remarks>
	/// For an open code block the copy costs the characters it returns. For an open text block it costs the length
	/// of the block, as reading <see cref="OpenBlock"/> does.
	/// </remarks>
	public string GetOpenBlockText(int start)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(start);

		if (_state != BlockKind.Code)
			return OpenBlock?.Text is { } text && start < text.Length ? text[start..] : string.Empty;

		int length = OpenBlockLength;

		if (start >= length)
			return string.Empty;

		// The text is the lines, without the terminators at their end while no line is arriving, and then the arriving line without the
		// indentation of the fence.
		int linesLength = _partialLine.Length == 0 ? length : _lines.Length;
		string fromLines = start < linesLength ? _lines.ToString(start, linesLength - start) : string.Empty;

		if (_partialLine.Length == 0)
			return fromLines;

		int skipped = CountFenceIndent() + Math.Max(0, start - linesLength);

		return fromLines + _partialLine.ToString(skipped, _partialLine.Length - skipped);
	}

	/// <summary>Ends the text: the last line counts as a whole line, and the open block closes.</summary>
	/// <remarks>
	/// A text that ends inside a code fence closes the code block as it is. Completing twice does nothing.
	/// </remarks>
	internal void Complete()
	{
		if (IsComplete)
			return;

		_isOpenBlockCurrent = false;

		if (_partialLine.Length > 0)
		{
			string line = _partialLine.ToString();

			_partialLine.Clear();
			_isPartialLineDecided = false;

			ProcessLine(line);
		}

		if (_state == BlockKind.Code)
			CloseCode();
		else
			CloseText();

		IsComplete = true;
	}

	private static bool TryReadOpeningFence(string line, out char character, out int length, out int indent, out string? language)
	{
		character = '\0';
		length = 0;
		language = null;

		indent = CountLeadingSpaces(line);

		if (indent > 3 || indent >= line.Length || line[indent] is not ('`' or '~'))
			return false;

		character = line[indent];

		int index = indent;

		while (index < line.Length && line[index] == character)
			index++;

		length = index - indent;

		if (length < 3)
			return false;

		string info = line[index..].Trim();

		// An info string of backticks would end the fence on its own line, which makes it inline code and no fence.
		if (character == '`' && info.Contains('`', StringComparison.Ordinal))
			return false;

		int space = info.IndexOfAny([' ', '\t']);

		language =
			info.Length == 0 ? null
			: space < 0 ? info
			: info[..space];

		return true;
	}

	private static bool IsClosingFence(string line, char character, int length)
	{
		int indent = CountLeadingSpaces(line);

		if (indent > 3)
			return false;

		int index = indent;

		while (index < line.Length && line[index] == character)
			index++;

		return index - indent >= length && string.IsNullOrWhiteSpace(line[index..]);
	}

	// A definition is "[label]:" or "[^label]:" after at most three spaces, and the label holds no closing bracket.
	private static bool IsDefinition(string line)
	{
		int indent = CountLeadingSpaces(line);

		if (indent > 3 || indent >= line.Length || line[indent] != '[')
			return false;

		int close = line.IndexOf(']', indent + 1);

		if (close < 0 || close + 1 >= line.Length || line[close + 1] != ':')
			return false;

		// The label is what stands between the brackets, without the caret of a footnote.
		int labelStart = line[indent + 1] == '^' ? indent + 2 : indent + 1;

		return close > labelStart;
	}

	private static bool IsListItem(string line)
	{
		int indent = CountLeadingSpaces(line);

		if (indent > 3 || indent >= line.Length)
			return false;

		char first = line[indent];

		if (first is '-' or '*' or '+')
			return indent + 1 < line.Length && line[indent + 1] == ' ';

		int digits = indent;

		while (digits < line.Length && char.IsAsciiDigit(line[digits]))
			digits++;

		return digits > indent && digits - indent <= 9 && digits + 1 < line.Length && line[digits] is '.' or ')' && line[digits + 1] == ' ';
	}

	private static int CountLeadingSpaces(string line)
	{
		int count = 0;

		while (count < line.Length && line[count] == ' ')
			count++;

		return count;
	}

	private void ProcessLine(string line)
	{
		InspectedCharacterCount += line.Length;

		if (_state == BlockKind.Code)
		{
			if (IsClosingFence(line, _fenceCharacter, _fenceLength))
				CloseCode();
			else
				AppendCodeLine(RemoveFenceIndent(line));

			return;
		}

		if (
			TryReadOpeningFence(
				line,
				character: out char fenceCharacter,
				length: out int fenceLength,
				indent: out int fenceIndent,
				out string? language
			)
		)
		{
			CloseText();

			_state = BlockKind.Code;
			_fenceCharacter = fenceCharacter;
			_fenceLength = fenceLength;
			_fenceIndent = fenceIndent;
			_codeTrailingTerminators = 0;
			_language = language;

			return;
		}

		if (string.IsNullOrWhiteSpace(line))
		{
			if (_state == BlockKind.Text)
				_heldBlankLines++;

			return;
		}

		if (!HasDefinitions && IsDefinition(line))
			HasDefinitions = true;

		if (_state == BlockKind.Text && _heldBlankLines > 0 && !ContinuesBlock(line))
			CloseText();

		if (_state == BlockKind.None)
		{
			_state = BlockKind.Text;
			_blockIsList = IsListItem(line);
		}

		_lines.Append('\n', _heldBlankLines).Append(line).Append('\n');
		_heldBlankLines = 0;
	}

	// CommonMark removes up to as many leading spaces from each line of the code as the opening fence has.
	private string RemoveFenceIndent(string line) => line[Math.Min(CountLeadingSpaces(line), _fenceIndent)..];

	// The number of leading spaces of the arriving line that the fence indentation removes.
	private int CountFenceIndent()
	{
		int count = 0;

		while (count < _partialLine.Length && count < _fenceIndent && _partialLine[count] == ' ')
			count++;

		return count;
	}

	private void AppendCodeLine(string line)
	{
		_lines.Append(line).Append('\n');
		_codeTrailingTerminators = line.Length == 0 ? _codeTrailingTerminators + 1 : 1;
	}

	private StreamedMarkdownBlock? BuildOpenBlock()
	{
		if (_state == BlockKind.Code)
		{
			string code = _lines.ToString();

			code = _partialLine.Length == 0 ? code.TrimEnd('\n') : code + RemoveFenceIndent(_partialLine.ToString());

			return new StreamedMarkdownBlock(StreamedMarkdownBlockKind.Code, code, _language);
		}

		if (_state == BlockKind.Text)
		{
			string text = _lines.ToString().TrimEnd('\n');

			if (_partialLine.Length > 0)
				text += new string('\n', _heldBlankLines + 1) + _partialLine;

			return new StreamedMarkdownBlock(StreamedMarkdownBlockKind.Text, text);
		}

		return _partialLine.Length == 0 ? null : new StreamedMarkdownBlock(StreamedMarkdownBlockKind.Text, _partialLine.ToString());
	}

	// Closes the text block when the line so far starts a new block. A line that continues the block, or starts another, is decided for good,
	// because more characters change neither answer. Only a prefix of a list marker stays undecided, and that is a dozen characters at most.
	private void DecidePartialLine()
	{
		PartialLineKind kind = ClassifyPartialLineKind();

		if (kind == PartialLineKind.StartsBlock)
			CloseText();

		_isPartialLineDecided = kind != PartialLineKind.Undecided;
	}

	private PartialLineKind ClassifyPartialLineKind()
	{
		string line = _partialLine.ToString();

		InspectedCharacterCount += line.Length;

		if (ContinuesBlock(line))
			return PartialLineKind.Continues;

		string rest = line.TrimStart(' ');

		return _blockIsList && IsListItemPrefix(rest) ? PartialLineKind.Undecided : PartialLineKind.StartsBlock;
	}

	private static bool IsListItemPrefix(string text)
	{
		if (text.Length == 1 && text[0] is '-' or '*' or '+')
			return true;

		int digits = text.Length > 0 && text[^1] is '.' or ')' ? text.Length - 1 : text.Length;

		return digits is > 0 and <= 9 && text.AsSpan(0, digits).IndexOfAnyExceptInRange('0', '9') < 0;
	}

	private bool ContinuesBlock(string line) =>
		line.StartsWith("  ", StringComparison.Ordinal) || line[0] == '\t' || (_blockIsList && IsListItem(line));

	private void CloseText()
	{
		if (_state == BlockKind.Text)
		{
			string text = _lines.ToString().TrimEnd('\n');

			if (text.Length > 0)
				_closed.Add(new StreamedMarkdownBlock(StreamedMarkdownBlockKind.Text, text));
		}

		_lines.Clear();

		_heldBlankLines = 0;
		_state = BlockKind.None;
	}

	private void CloseCode()
	{
		_closed.Add(new StreamedMarkdownBlock(StreamedMarkdownBlockKind.Code, _lines.ToString().TrimEnd('\n'), _language));

		_lines.Clear();

		_language = null;
		_state = BlockKind.None;
	}

	private enum PartialLineKind
	{
		Continues,
		StartsBlock,
		Undecided,
	}

	private enum BlockKind
	{
		None,
		Text,
		Code,
	}
}
