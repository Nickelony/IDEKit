namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>Bounds what the editor commands may reach.</summary>
public sealed record EditorCommandOptions
{
	private TimeSpan _workspaceSymbolLoadWait = TimeSpan.FromSeconds(10);

	/// <summary>The options the commands use when a host sets none.</summary>
	public static EditorCommandOptions Default { get; } = new();

	/// <summary>
	/// The fully qualified folders that a path argument must lie in, or <see langword="null"/> to accept any path. A relative path starts
	/// at the first folder.
	/// </summary>
	/// <remarks>
	/// A path outside every folder is refused before the host sees it. A document that is not a file, such as an untitled one, has no path to test,
	/// so the host decides about it in <see cref="EditorCommandHooks.OpenDocumentAsync"/>.
	/// </remarks>
	public IReadOnlyList<string>? WorkspaceRoots { get; init; }

	/// <summary>
	/// How long a workspace symbol search that found nothing waits for a provider that is still loading its projects before it asks again.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned wait is negative.</exception>
	/// <remarks>
	/// A server that loads a workspace answers an empty list until it has finished, which reads like a search with no match.
	/// <see cref="TimeSpan.Zero"/> asks once and answers at once.
	/// </remarks>
	public TimeSpan WorkspaceSymbolLoadWait
	{
		get => _workspaceSymbolLoadWait;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, TimeSpan.Zero);
			_workspaceSymbolLoadWait = value;
		}
	}
}
