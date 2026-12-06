using Nickelony.Toolkit.FileOperations;

namespace Nickelony.Samples;

/// <summary>
/// Settles the name conflicts of a move or a copy in the explorer with one answer for all of them, which the window
/// asks the user for.
/// </summary>
/// <remarks>
/// The explorer asks once for the conflicts of an operation, before it changes anything, and keeps both items
/// while no window answers. A <see cref="SingleAnswerConflictResolver"/> gives every conflict the one answer.
/// </remarks>
internal sealed class SampleConflictResolver : IFileConflictResolver
{
	private readonly SingleAnswerConflictResolver _resolver;

	internal SampleConflictResolver() => _resolver = new SingleAnswerConflictResolver(AskAsync);

	/// <summary>Asks the user how to settle the conflicts, or <see langword="null"/> to keep both items.</summary>
	internal Func<IReadOnlyList<FileConflict>, Task<FileConflictPolicy>>? DecideAsync { get; set; }

	public Task<IReadOnlyList<FileConflictPolicy>> ResolveAsync(IReadOnlyList<FileConflict> conflicts, CancellationToken cancellationToken) =>
		_resolver.ResolveAsync(conflicts, cancellationToken);

	private async Task<FileConflictPolicy> AskAsync(IReadOnlyList<FileConflict> conflicts, CancellationToken cancellationToken)
	{
		return DecideAsync is null ? FileConflictPolicy.KeepBoth : await DecideAsync(conflicts);
	}
}
