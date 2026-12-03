using System.Globalization;
using System.Text;

namespace Nickelony.Lsp.Client;

/// <summary>
/// Reads lines from a text stream and throws a <see cref="ServerOutputLimitException"/> when one grows past the bound
/// without ending.
/// </summary>
/// <remarks>
/// A line ends at a line feed, a carriage return or a carriage return followed by a line feed,
/// as <see cref="StreamReader.ReadLine"/> reads them. The reader holds at most the bound plus one buffer, so a stream
/// with no line break cannot grow it without limit.
/// </remarks>
internal sealed class BoundedLineReader
{
	private const int BufferLength = 4096;

	private readonly TextReader _reader;
	private readonly int? _maxLineCharacters;
	private readonly char[] _buffer = new char[BufferLength];
	private readonly StringBuilder _line = new();

	private int _position;
	private int _length;

	private bool _skipLineFeed;

	/// <param name="reader">The reader of the text stream.</param>
	/// <param name="maxLineCharacters">The most characters one line may hold, or <see langword="null"/> for no bound.</param>
	internal BoundedLineReader(TextReader reader, int? maxLineCharacters)
	{
		_reader = reader;
		_maxLineCharacters = maxLineCharacters;
	}

	/// <summary>Reads the next line.</summary>
	/// <param name="cancellationToken">A token that can cancel the read.</param>
	/// <returns>The line without its terminator, or <see langword="null"/> at the end of the stream.</returns>
	/// <exception cref="ServerOutputLimitException">A line holds more characters than the bound allows.</exception>
	internal async ValueTask<string?> ReadLineAsync(CancellationToken cancellationToken)
	{
		_line.Clear();

		while (true)
		{
			if (_position == _length)
			{
				_length = await _reader.ReadAsync(_buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
				_position = 0;

				if (_length == 0)
					return TakeLine(atEndOfStream: true);
			}

			if (TryReadBufferedLine(out string? line))
				return line;
		}
	}

	/// <summary>
	/// Consumes the buffered characters up to the next line terminator, and keeps the rest of the line
	/// for the next read.
	/// </summary>
	/// <param name="line">The completed line, or <see langword="null"/> when the buffer ended inside it.</param>
	/// <returns><see langword="true"/> when a line terminator ended the line.</returns>
	private bool TryReadBufferedLine(out string? line)
	{
		line = null;

		if (_skipLineFeed)
		{
			_skipLineFeed = false;

			if (_buffer[_position] == '\n' && ++_position == _length)
				return false;
		}

		ReadOnlySpan<char> pending = _buffer.AsSpan(_position, _length - _position);
		int terminator = pending.IndexOfAny('\r', '\n');

		if (terminator < 0)
		{
			Append(pending);
			_position = _length;

			return false;
		}

		Append(pending[..terminator]);

		_skipLineFeed = pending[terminator] == '\r';
		_position += terminator + 1;

		line = TakeLine(atEndOfStream: false);
		return true;
	}

	private string? TakeLine(bool atEndOfStream)
	{
		if (atEndOfStream && _line.Length == 0)
			return null;

		string line = _line.ToString();

		_line.Clear();
		return line;
	}

	private void Append(ReadOnlySpan<char> text)
	{
		if (_maxLineCharacters is { } maxLineCharacters && _line.Length + text.Length > maxLineCharacters)
		{
			throw new ServerOutputLimitException(
				string.Create(
					CultureInfo.InvariantCulture,
					$"The language server wrote more than {maxLineCharacters} characters of standard error without a line break, which is the {nameof(LanguageServerOutputOptions.MaxStandardErrorLineCharacters)} of {nameof(LanguageServerOutputOptions)}; the session ended. Raise the bound, or set it to null to remove it."
				)
			);
		}

		_line.Append(text);
	}
}
