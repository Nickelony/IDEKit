namespace Nickelony.Toolkit.TreeList;

/// <summary>
/// Collects the characters typed in quick succession, so typing a name jumps to the row that starts with it.
/// </summary>
internal sealed class TreeListTypeAheadBuffer
{
	private readonly TimeProvider _timeProvider;
	private readonly TimeSpan _timeout;

	private long _lastTimestamp;

	internal TreeListTypeAheadBuffer(TimeProvider timeProvider, TimeSpan timeout)
	{
		_timeProvider = timeProvider;
		_timeout = timeout;
	}

	/// <summary>
	/// Whether the buffer holds one character repeated, which cycles through the rows that start with it.
	/// </summary>
	internal bool IsRepeatedCharacter => Buffer.Length > 0 && Buffer.All(character => character == Buffer[0]);

	internal string Buffer { get; private set; } = string.Empty;

	/// <summary>Adds typed text to the buffer, which it empties first after a pause longer than the timeout.</summary>
	internal string Append(string text)
	{
		long now = _timeProvider.GetTimestamp();

		if (Buffer.Length > 0 && _timeProvider.GetElapsedTime(_lastTimestamp, now) > _timeout)
			Buffer = string.Empty;

		_lastTimestamp = now;
		Buffer += text;

		return Buffer;
	}

	internal void Reset() => Buffer = string.Empty;
}
