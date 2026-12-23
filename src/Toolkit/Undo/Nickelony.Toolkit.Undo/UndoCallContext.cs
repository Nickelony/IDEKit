namespace Nickelony.Toolkit.Undo;

/// <summary>What the flow of a call has open itself, which holds no place against the call.</summary>
/// <param name="Open">
/// The groups that the flow works in and that the author of the call opened, and the group that the call names. A group
/// of another author around them holds its places against the call as that of any other flow does. A save and a revert
/// have all groups of the flow here, because the flow stands still in them and neither changes what they did.
/// </param>
/// <param name="Run">The run whose entry made the call, or <see langword="null"/> outside a run.</param>
internal sealed record UndoCallContext(IReadOnlyCollection<UndoOpenChange> Open, UndoRun? Run)
{
	/// <summary>A caller that has nothing open.</summary>
	internal static UndoCallContext Outsider { get; } = new([], Run: null);

	internal bool Owns(UndoOpenChange open) => Open.Contains(open);

	/// <summary>Whether an entry of a run made the call, so the run waits for it.</summary>
	internal bool IsInside(UndoPlayback playback) => Run?.IsInside(playback.Run) == true;
}
