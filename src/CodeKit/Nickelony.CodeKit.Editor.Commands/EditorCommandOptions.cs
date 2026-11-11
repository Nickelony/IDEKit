namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>Bounds what the editor commands may reach.</summary>
public sealed record EditorCommandOptions
{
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
}
