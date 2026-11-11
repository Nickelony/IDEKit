namespace Nickelony.Toolkit.TreeList;

/// <summary>Collects the characters typed in quick succession, so typing a name jumps to the row that starts with it.</summary>
internal sealed class TreeListTypeAheadBuffer
{
	private readonly TimeProvider _timeProvider;
	private readonly TimeSpan _timeout;

	private string _buffer = string.Empty;
	private long _lastTimestamp;

	internal TreeListTypeAheadBuffer(TimeProvider timeProvider, TimeSpan timeout)
	{
		_timeProvider = timeProvider;
		_timeout = timeout;
	}

	/// <summary>Whether the buffer holds one character repeated, which cycles through the rows that start with it.</summary>
	internal bool IsRepeatedCharacter => _buffer.Length > 0 && _buffer.All(character => character == _buffer[0]);

	internal string Buffer => _buffer;

	/// <summary>Adds typed text to the buffer, which a pause longer than the timeout empties first.</summary>
	internal string Append(string text)
	{
		long now = _timeProvider.GetTimestamp();

		if (_buffer.Length > 0 && _timeProvider.GetElapsedTime(_lastTimestamp, now) > _timeout)
			_buffer = string.Empty;

		_lastTimestamp = now;
		_buffer += text;

		return _buffer;
	}

	internal void Reset() => _buffer = string.Empty;
}
