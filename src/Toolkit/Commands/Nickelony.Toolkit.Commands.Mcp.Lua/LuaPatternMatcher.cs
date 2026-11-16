using Lua;

namespace Nickelony.Toolkit.Commands.Mcp.Lua;

/// <summary>
/// Matches a Lua pattern against a string, one start position at a time, and checks a cancellation token
/// while it matches.
/// </summary>
/// <remarks>
/// <para>
/// A pattern with several repetitions backtracks,
/// so one call of <c>string.find</c> can run for longer than any time bound when the matcher of the interpreter
/// does the work. This matcher follows the algorithm of the reference implementation of Lua 5.2 and counts its steps,
/// so a token that is canceled ends a match within a few thousand steps. A class reads a UTF-16 code unit
/// as the interpreter does, so <c>%a</c> matches any letter, and only <c>%p</c> and <c>%x</c> stay with ASCII.
/// </para>
/// <para>
/// A matcher holds the captures of one match and is not safe for use from several threads at once.
/// </para>
/// </remarks>
internal sealed class LuaPatternMatcher
{
	private const char Escape = '%';

	private const int MaxCaptures = 32;

	/// <summary>The most nested calls of the matcher, which the reference implementation also limits.</summary>
	private const int MaxMatchDepth = 200;

	private const int CaptureUnfinished = -1;
	private const int CapturePosition = -2;

	private const int StepsBetweenChecks = 4096;

	private readonly LuaState _state;

	private readonly string _source;
	private readonly string _pattern;

	private readonly int[] _captureStarts = new int[MaxCaptures];
	private readonly int[] _captureLengths = new int[MaxCaptures];

	private CancellationToken _cancellationToken;

	private int _level;
	private int _matchDepth;
	private int _steps;

	/// <param name="state">The state that raises the errors of a malformed pattern.</param>
	/// <param name="source">The string to search.</param>
	/// <param name="pattern">
	/// The pattern, without the anchor that <c>string.find</c> and <c>string.gsub</c> strip.
	/// </param>
	internal LuaPatternMatcher(LuaState state, string source, string pattern)
	{
		_state = state;
		_source = source;
		_pattern = pattern;
	}

	/// <summary>
	/// Whether a pattern holds none of the characters that give a pattern its meaning, so a plain search finds
	/// the same text.
	/// </summary>
	/// <param name="pattern">The pattern to read.</param>
	/// <returns><see langword="true"/> when the pattern is a plain text; otherwise, <see langword="false"/>.</returns>
	internal static bool IsPlainText(string pattern) => pattern.AsSpan().IndexOfAny("^$*+?.([%-") < 0;

	/// <summary>Matches the pattern at one position of the string.</summary>
	/// <param name="sourceIndex">The position in the string where the match must start.</param>
	/// <param name="patternIndex">
	/// The position in the pattern where matching starts, after the anchor when there is one.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the match.</param>
	/// <returns>The position in the string after the match, or -1 when the pattern does not match there.</returns>
	/// <exception cref="LuaRuntimeException">
	/// The pattern is malformed, or it nests deeper than the matcher allows.
	/// </exception>
	internal int MatchAt(int sourceIndex, int patternIndex, CancellationToken cancellationToken)
	{
		_cancellationToken = cancellationToken;
		_level = 0;
		_matchDepth = MaxMatchDepth;

		return Match(sourceIndex, patternIndex);
	}

	/// <summary>Reads the captures of the last match.</summary>
	/// <param name="start">The position where the match started.</param>
	/// <param name="end">The position after the match.</param>
	/// <param name="includeWholeMatch">
	/// Whether a pattern without captures gives the whole match as its one capture.
	/// </param>
	/// <returns>The captures in order: a string, or the position of a position capture.</returns>
	/// <exception cref="LuaRuntimeException">A capture is still open.</exception>
	internal LuaValue[] GetCaptures(int start, int end, bool includeWholeMatch)
	{
		int count = _level == 0 && includeWholeMatch ? 1 : _level;
		var captures = new LuaValue[count];

		for (int index = 0; index < count; index++)
			captures[index] = GetCapture(index, start, end);

		return captures;
	}

	/// <summary>Reads one capture of the last match.</summary>
	/// <param name="index">
	/// The zero-based index of the capture, where 0 is the whole match for a pattern without captures.
	/// </param>
	/// <param name="start">The position where the match started.</param>
	/// <param name="end">The position after the match.</param>
	/// <returns>A string, or the position of a position capture.</returns>
	/// <exception cref="LuaRuntimeException">The capture does not exist or is still open.</exception>
	internal LuaValue GetCapture(int index, int start, int end)
	{
		if (index >= _level)
			return index == 0 ? new LuaValue(GetMatchText(start, end)) : throw Error("invalid capture index");

		int length = _captureLengths[index];

		return length switch
		{
			CaptureUnfinished => throw Error("unfinished capture"),
			CapturePosition => new LuaValue(_captureStarts[index] + 1.0),
			_ => new LuaValue(_source.Substring(_captureStarts[index], length)),
		};
	}

	/// <summary>Reads the text that the last match covered.</summary>
	/// <param name="start">The position where the match started.</param>
	/// <param name="end">The position after the match.</param>
	/// <returns>The matched text, whatever the captures hold.</returns>
	internal string GetMatchText(int start, int end) => _source[start..end];

	private LuaRuntimeException Error(string message) => new(_state, new LuaValue(message), 1);

	private char PatternAt(int index) => index < _pattern.Length ? _pattern[index] : '\0';

	// A step is one decision of the matcher, and a check of the token every few thousand of them costs nothing a script can measure.
	private void Step()
	{
		if ((++_steps & (StepsBetweenChecks - 1)) == 0)
			_cancellationToken.ThrowIfCancellationRequested();
	}

	// The calls nest, so the depth is counted here and each exit of Matching gives it back.
	private int Match(int sourceIndex, int patternIndex)
	{
		if (_matchDepth-- == 0)
			throw Error("pattern too complex");

		int end = Matching(sourceIndex, patternIndex);

		_matchDepth++;

		return end;
	}

	// The reference implementation jumps back to the top for a pattern item that needs no recursion, and the loop does the same.
	private int Matching(int s, int p)
	{
		while (true)
		{
			Step();

			if (p == _pattern.Length)
				return s;

			switch (_pattern[p])
			{
				case '(':
					return PatternAt(p + 1) == ')' ? StartCapture(s, p + 2, CapturePosition) : StartCapture(s, p + 1, CaptureUnfinished);

				case ')':
					return EndCapture(s, p + 1);

				case '$' when p + 1 == _pattern.Length:
					return s == _source.Length ? s : -1;

				case Escape when PatternAt(p + 1) == 'b':
					s = MatchBalance(s, p + 2);

					if (s == -1)
						return -1;

					p += 4;
					continue;

				case Escape when PatternAt(p + 1) == 'f':
					p += 2;

					if (PatternAt(p) != '[')
						throw Error("missing '[' after '%f' in pattern");

					int classEnd = ClassEnd(p);

					char previous = s == 0 ? '\0' : _source[s - 1];
					char current = s < _source.Length ? _source[s] : '\0';

					if (MatchBracketClass(previous, p, classEnd - 1) || !MatchBracketClass(current, p, classEnd - 1))
						return -1;

					p = classEnd;
					continue;

				case Escape when PatternAt(p + 1) is >= '0' and <= '9':
					s = MatchCapture(s, PatternAt(p + 1));

					if (s == -1)
						return -1;

					p += 2;
					continue;

				default:
					int itemEnd = ClassEnd(p);
					char suffix = PatternAt(itemEnd);

					if (!SingleMatch(s, p, itemEnd))
					{
						// An item that may match nothing lets the pattern go on without it.
						if (suffix is '*' or '?' or '-')
						{
							p = itemEnd + 1;
							continue;
						}

						return -1;
					}

					switch (suffix)
					{
						case '?':
							int optional = Match(s + 1, itemEnd + 1);

							if (optional != -1)
								return optional;

							p = itemEnd + 1;
							continue;

						case '+':
							return MaxExpand(s + 1, p, itemEnd);

						case '*':
							return MaxExpand(s, p, itemEnd);

						case '-':
							return MinExpand(s, p, itemEnd);

						default:
							s++;
							p = itemEnd;

							continue;
					}
			}
		}
	}

	private int ClassEnd(int p)
	{
		char first = _pattern[p++];

		if (first == Escape)
		{
			if (p == _pattern.Length)
				throw Error("malformed pattern (ends with '%')");

			return p + 1;
		}

		if (first != '[')
			return p;

		if (PatternAt(p) == '^')
			p++;

		do
		{
			if (p == _pattern.Length)
				throw Error("malformed pattern (missing ']')");

			// An escape hides the character after it, so %] does not close the class.
			if (_pattern[p++] == Escape && p < _pattern.Length)
				p++;
		} while (PatternAt(p) != ']');

		return p + 1;
	}

	private bool SingleMatch(int s, int p, int itemEnd)
	{
		if (s >= _source.Length)
			return false;

		char c = _source[s];

		return _pattern[p] switch
		{
			'.' => true,
			Escape => MatchClass(c, PatternAt(p + 1)),
			'[' => MatchBracketClass(c, p, itemEnd - 1),
			char literal => literal == c,
		};
	}

	private static bool MatchClass(char c, char classChar)
	{
		bool matches;

		switch (char.ToLowerInvariant(classChar))
		{
			case 'a':
				matches = char.IsLetter(c);
				break;

			case 'c':
				matches = char.IsControl(c);
				break;

			case 'd':
				matches = char.IsDigit(c);
				break;

			case 'g':
				matches = !char.IsControl(c) && !char.IsWhiteSpace(c);
				break;

			case 'l':
				matches = char.IsLower(c);
				break;

			case 'p':
				matches = c is > ' ' and < '\u007F' && !char.IsAsciiLetterOrDigit(c);
				break;

			case 's':
				matches = char.IsWhiteSpace(c);
				break;

			case 'u':
				matches = char.IsUpper(c);
				break;

			case 'w':
				matches = char.IsLetterOrDigit(c);
				break;

			case 'x':
				matches = char.IsAsciiHexDigit(c);
				break;

			default:
				return classChar == c;
		}

		return char.IsAsciiLetterUpper(classChar) ? !matches : matches;
	}

	// The set runs from the opening bracket at p to the closing bracket at setEnd.
	private bool MatchBracketClass(char c, int p, int setEnd)
	{
		bool isPositive = true;

		if (PatternAt(p + 1) == '^')
		{
			isPositive = false;
			p++;
		}

		while (++p < setEnd)
		{
			if (_pattern[p] == Escape)
			{
				p++;

				if (MatchClass(c, PatternAt(p)))
					return isPositive;
			}
			else if (PatternAt(p + 1) == '-' && p + 2 < setEnd)
			{
				p += 2;

				if (_pattern[p - 2] <= c && c <= _pattern[p])
					return isPositive;
			}
			else if (_pattern[p] == c)
			{
				return isPositive;
			}
		}

		return !isPositive;
	}

	private int MatchBalance(int s, int p)
	{
		if (p >= _pattern.Length - 1)
			throw Error("malformed pattern (missing arguments to '%b')");

		if (s >= _source.Length || _source[s] != _pattern[p])
			return -1;

		char open = _pattern[p];
		char close = _pattern[p + 1];

		int depth = 1;

		while (++s < _source.Length)
		{
			Step();

			if (_source[s] == close)
			{
				if (--depth == 0)
					return s + 1;
			}
			else if (_source[s] == open)
			{
				depth++;
			}
		}

		return -1;
	}

	private int MaxExpand(int s, int p, int itemEnd)
	{
		int count = 0;

		while (SingleMatch(s + count, p, itemEnd))
		{
			count++;
			Step();
		}

		// Keep trying the rest of the pattern with one repetition fewer, from the most down to none.
		for (; count >= 0; count--)
		{
			Step();

			int end = Match(s + count, itemEnd + 1);

			if (end != -1)
				return end;
		}

		return -1;
	}

	private int MinExpand(int s, int p, int itemEnd)
	{
		while (true)
		{
			Step();

			int end = Match(s, itemEnd + 1);

			if (end != -1)
				return end;

			if (!SingleMatch(s, p, itemEnd))
				return -1;

			s++;
		}
	}

	private int StartCapture(int s, int p, int what)
	{
		if (_level >= MaxCaptures)
			throw Error("too many captures");

		_captureStarts[_level] = s;
		_captureLengths[_level] = what;

		_level++;

		int end = Match(s, p);

		// A match that failed leaves no capture behind.
		if (end == -1)
			_level--;

		return end;
	}

	private int EndCapture(int s, int p)
	{
		int index = CaptureToClose();

		_captureLengths[index] = s - _captureStarts[index];

		int end = Match(s, p);

		if (end == -1)
			_captureLengths[index] = CaptureUnfinished;

		return end;
	}

	private int CaptureToClose()
	{
		for (int index = _level - 1; index >= 0; index--)
		{
			if (_captureLengths[index] == CaptureUnfinished)
				return index;
		}

		throw Error("invalid pattern capture");
	}

	private int MatchCapture(int s, char digit)
	{
		int index = digit - '1';

		if (index < 0 || index >= _level || _captureLengths[index] == CaptureUnfinished)
			throw Error($"invalid capture index %{index + 1}");

		int length = _captureLengths[index];

		// A position capture holds no text, so nothing equals it.
		if (
			length < 0
			|| _source.Length - s < length
			|| string.CompareOrdinal(strA: _source, indexA: _captureStarts[index], strB: _source, indexB: s, length) != 0
		)
		{
			return -1;
		}

		return s + length;
	}
}
