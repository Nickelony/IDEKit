namespace Nickelony.Toolkit.Undo;

/// <summary>What the flow of a call has open itself, which holds no place against the call.</summary>
/// <param name="Open">
/// The groups that the flow works in and that the author of the call opened, and the group that the call names. A group
/// of another author around them holds its places against the call as that of any other flow does. A save and a revert
/// have all groups of the flow here, because the flow stands still in them and neither changes what they did. A call
/// from inside a run has here what was free to the call that started the run, and the group that the run takes back.
/// </param>
/// <param name="Run">The run whose entry made the call, or <see langword="null"/> outside a run.</param>
internal sealed record UndoCallContext(IReadOnlyCollection<UndoOpenChange> Open, UndoRun? Run)
{
	/// <summary>A caller that has nothing open.</summary>
	internal static UndoCallContext Outsider { get; } = new([], Run: null);

	/// <summary>
	/// The blocks that were there when the call was made. One that began later does not hold the call up, so a call that waits
	/// for its turn ends as if it had it at once. A call from inside a run has the blocks of the call that started the run.
	/// </summary>
	internal IReadOnlyList<UndoBlock> Blocks { get; init; } = [];

	/// <summary>The same call, to which more is free.</summary>
	internal UndoCallContext With(IEnumerable<UndoOpenChange> open) => this with { Open = [.. Open, .. open] };

	internal bool Owns(UndoOpenChange open) => Open.Contains(open);

	/// <summary>Whether an entry of a run made the call, so the run waits for it.</summary>
	internal bool IsInside(UndoPlayback playback) => Run?.IsInside(playback.Run) == true;
}
