using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace Nickelony.Toolkit.Subprocess;

/// <summary>
/// Splits the text of a redirected stream into lines and hands each line to a host callback while the process runs.
/// </summary>
/// <remarks>
/// A line ends at a line feed, and the carriage return before it is dropped, also when the line
/// holds exactly <see cref="MaxLineCharacters"/> characters. A line that reaches <see cref="MaxLineCharacters"/> characters
/// is delivered in pieces, so a stream without line terminators cannot grow the buffer without bound. The callback runs
/// on the caller's thread; an exception it throws ends the callbacks, and the splitter drops the rest of the text
/// so the stream keeps draining.
/// </remarks>
internal sealed class OutputLineSplitter
{
	/// <summary>The length at which a line that has not ended is delivered in pieces.</summary>
	internal const int MaxLineCharacters = 65_536;

	private readonly Action<string> _lineReceived;
	private readonly StringBuilder _line = new();

	private bool _isEnded;

	// A carriage return that follows a full line may be the first half of its CRLF, so it waits for the next character.
	private bool _holdsCarriageReturn;

	internal OutputLineSplitter(Action<string> lineReceived) => _lineReceived = lineReceived;

	/// <summary>Adds text read from the stream and delivers every line it completes.</summary>
	/// <param name="text">The characters read.</param>
	internal void Append(ReadOnlySpan<char> text)
	{
		if (_isEnded)
			return;

		while (!text.IsEmpty)
		{
			int terminator = text.IndexOf('\n');

			ReadOnlySpan<char> piece = terminator < 0 ? text : text[..terminator];

			AppendPiece(piece);

			if (_isEnded)
				return;

			if (terminator < 0)
				return;

			Deliver(trimCarriageReturn: true);

			text = text[(terminator + 1)..];
		}
	}

	/// <summary>Delivers the text after the last line terminator, when the stream has closed.</summary>
	internal void Complete()
	{
		if (!_isEnded && _line.Length > 0)
			Deliver(trimCarriageReturn: true);
	}

	private void AppendPiece(ReadOnlySpan<char> piece)
	{
		while (!piece.IsEmpty)
		{
			if (_line.Length == MaxLineCharacters)
			{
				if (!_holdsCarriageReturn && piece[0] == '\r')
				{
					_holdsCarriageReturn = true;
					piece = piece[1..];

					continue;
				}

				Deliver(trimCarriageReturn: false);

				if (_isEnded)
					return;

				if (_holdsCarriageReturn)
				{
					_ = _line.Append('\r');
					_holdsCarriageReturn = false;
				}

				continue;
			}

			int count = Math.Min(MaxLineCharacters - _line.Length, piece.Length);

			_line.Append(piece[..count]);
			piece = piece[count..];
		}
	}

	[SuppressMessage(
		"Design",
		"CA1031:Do not catch general exception types",
		Justification = "A host callback must not stop the drain of the pipe, or the child blocks on a full buffer."
	)]
	private void Deliver(bool trimCarriageReturn)
	{
		if (trimCarriageReturn && _holdsCarriageReturn)
			_holdsCarriageReturn = false;
		else if (trimCarriageReturn && _line.Length > 0 && _line[^1] == '\r')
			_line.Length--;

		string line = _line.ToString();

		_line.Clear();

		try
		{
			_lineReceived(line);
		}
		catch (Exception)
		{
			_isEnded = true;
		}
	}
}
