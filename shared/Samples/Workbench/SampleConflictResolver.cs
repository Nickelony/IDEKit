using Nickelony.Toolkit.FileOperations;

namespace Nickelony.Samples;

/// <summary>
/// Settles the name conflicts of a move or a copy in the explorer with one answer for all of them, which the window
/// asks the user for.
/// </summary>
/// <remarks>
/// The explorer asks once for the conflicts of an operation, before it changes anything, and keeps both items
/// while no window answers.
/// </remarks>
internal sealed class SampleConflictResolver : IFileConflictResolver
{
	/// <summary>Asks the user how to settle the conflicts, or <see langword="null"/> to keep both items.</summary>
	internal Func<IReadOnlyList<FileConflict>, Task<FileConflictPolicy>>? DecideAsync { get; set; }

	public async Task<IReadOnlyList<FileConflictPolicy>> ResolveAsync(IReadOnlyList<FileConflict> conflicts, CancellationToken cancellationToken)
	{
		FileConflictPolicy answer = DecideAsync is null ? FileConflictPolicy.KeepBoth : await DecideAsync(conflicts);
		return [.. conflicts.Select(_ => answer)];
	}
}
