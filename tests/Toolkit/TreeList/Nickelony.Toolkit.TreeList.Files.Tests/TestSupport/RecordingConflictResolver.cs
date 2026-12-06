namespace Nickelony.Toolkit.TreeList.Files.Tests;

/// <summary>A conflict resolver that overwrites and records the context and the thread it was asked on.</summary>
internal sealed class RecordingConflictResolver : IFileConflictResolver
{
	public List<(SynchronizationContext? Context, int Thread)> Asked { get; } = [];

	public Task<IReadOnlyList<FileConflictPolicy>> ResolveAsync(IReadOnlyList<FileConflict> conflicts, CancellationToken cancellationToken)
	{
		Asked.Add((SynchronizationContext.Current, Environment.CurrentManagedThreadId));

		return Task.FromResult<IReadOnlyList<FileConflictPolicy>>([.. conflicts.Select(_ => FileConflictPolicy.Overwrite)]);
	}
}
