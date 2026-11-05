using System.Collections.Concurrent;

namespace Nickelony.Toolkit.WorkspaceState;

/// <summary>Hands out the lock that serializes the writes and the updates of one state file inside the process.</summary>
/// <remarks>
/// The lock belongs to the path and not to a store, so two stores over the same folder, and two threads, take turns.
/// The path is compared without regard to case, so two spellings of one file share a lock on a file system that ignores case. On a file
/// system that does not, two files whose names differ only in case wait for each other, which costs a moment and never a lost update. The set keeps
/// one semaphore for each state file that the process touched, which is a handful for a workspace.
/// </remarks>
internal static class StateFileLockSet
{
	private static readonly ConcurrentDictionary<string, SemaphoreSlim> s_locks = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>Returns the lock of a state file.</summary>
	/// <param name="filePath">The normalized path of the file.</param>
	internal static SemaphoreSlim For(string filePath) => s_locks.GetOrAdd(filePath, static _ => new SemaphoreSlim(1, 1));
}
