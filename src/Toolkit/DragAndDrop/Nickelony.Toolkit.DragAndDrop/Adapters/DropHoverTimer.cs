using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Toolkit.DragAndDrop.Adapters;

/// <summary>Reports that the pointer rested on one target for the delay, so the coordinator can expand it.</summary>
/// <param name="timeProvider">The clock of the delay.</param>
/// <param name="delay">How long the pointer rests before the hover is over.</param>
internal sealed class DropHoverTimer(TimeProvider timeProvider, TimeSpan delay)
{
	private bool _hasHover;
	private object? _key;
	private long _since;

	/// <summary>Records that the pointer rests on a key; a different key restarts the delay.</summary>
	/// <param name="key">The key of the hovered item.</param>
	internal void Rest(object key)
	{
		if (_hasHover && Equals(_key, key))
			return;

		_hasHover = true;
		_key = key;
		_since = timeProvider.GetTimestamp();
	}

	/// <summary>Forgets the hover.</summary>
	internal void Clear()
	{
		_hasHover = false;
		_key = null;
	}

	/// <summary>Takes the hovered key once the pointer rested on it for the delay.</summary>
	/// <param name="key">The key when the call returns <see langword="true"/>.</param>
	/// <returns><see langword="true"/> when the delay elapsed; the hover is over then.</returns>
	internal bool TryTakeElapsed([NotNullWhen(true)] out object? key)
	{
		key = null;

		if (!_hasHover || _key is not { } current || timeProvider.GetElapsedTime(_since) < delay)
			return false;

		key = current;
		Clear();

		return true;
	}
}
