namespace Nickelony.Toolkit.TreeList.Files.Tests;

/// <summary>A conflict resolver that answers one policy for every conflict and records what it was asked.</summary>
internal sealed class ScriptedConflictResolver(FileConflictPolicy answer) : IFileConflictResolver
{
	public List<IReadOnlyList<FileConflict>> Asked { get; } = [];

	public Task<IReadOnlyList<FileConflictPolicy>> ResolveAsync(IReadOnlyList<FileConflict> conflicts, CancellationToken cancellationToken)
	{
		Asked.Add(conflicts);
		return Task.FromResult<IReadOnlyList<FileConflictPolicy>>([.. conflicts.Select(_ => answer)]);
	}
}
