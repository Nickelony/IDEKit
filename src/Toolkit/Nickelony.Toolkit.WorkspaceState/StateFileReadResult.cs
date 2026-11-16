namespace Nickelony.Toolkit.WorkspaceState;

/// <summary>The bytes of a read of a state file, and whether they came from the recovery copy of the file.</summary>
/// <param name="Result">The result of the read.</param>
/// <param name="FromRecovery">
/// <see langword="true"/> when the file was missing and <paramref name="Result"/> describes
/// its recovery file; otherwise, <see langword="false"/>.
/// </param>
internal readonly record struct StateFileReadResult(WorkspaceStateReadResult<ReadOnlyMemory<byte>> Result, bool FromRecovery);
