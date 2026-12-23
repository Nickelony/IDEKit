namespace Nickelony.Toolkit.Undo;

/// <summary>
/// Gives the histories of a tracker to the runs, each history to one run at a time and in the order of the calls.
/// </summary>
/// <remarks>
/// <para>
/// A call takes all histories that it needs in one moment, or waits and holds none. Whatever two waiting calls want, neither
/// has what the other one waits for. The calls that came later wait behind it where they want the same history, so a call
/// whose step spans several histories keeps its turn while one of them is busy.
/// </para>
/// <para>
/// The caller holds the lock of the tracker. Which histories a call needs depends on the step that is the next one by then,
/// so the queue asks again after every change.
/// </para>
/// </remarks>
internal sealed class UndoLaneQueue
{
	private readonly List<UndoLaneRequest> _waiting = [];

	/// <summary>Puts a call at the end of the queue, which answers it at once when nothing is in its way.</summary>
	internal void Enter(UndoLaneRequest request)
	{
		_waiting.Add(request);
		Advance();
	}

	/// <summary>Takes a call out of the queue that no longer waits.</summary>
	/// <returns>Whether the call was still waiting.</returns>
	internal bool Leave(UndoLaneRequest request)
	{
		if (!_waiting.Remove(request))
			return false;

		Advance();
		return true;
	}

	/// <summary>Answers every call that can go on now or that may not wait any longer.</summary>
	internal void Advance()
	{
		if (_waiting.Count == 0)
			return;

		List<UndoLaneRequest> passed = [];

		foreach (UndoLaneRequest request in _waiting.ToArray())
		{
			if (request.TryAnswer(passed))
				_ = _waiting.Remove(request);
			else
				passed.Add(request);
		}
	}
}
