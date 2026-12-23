namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// Histories that a test keeps in the simplest way it can, to play the calls of a session beside the real ones.
/// </summary>
internal abstract class FakeHistories
{
	/// <summary>
	/// Makes a call that the real histories took, and returns what is different there, or <see langword="null"/> when
	/// nothing is.
	/// </summary>
	/// <param name="world">The world with the real histories, after the call.</param>
	/// <param name="call">The call.</param>
	/// <param name="result">What an undo or a redo answered.</param>
	public abstract Task<string?> CompareAsync(SessionTestHost world, ScriptedCall call, UndoResult? result);
}
