using Nickelony.CodeKit.Editor.Navigation;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>The host callbacks that the editor commands call to reach a document and an editor command.</summary>
public sealed class EditorCommandHooks
{
	/// <summary>
	/// Shows a document and returns the navigation target of the editor that shows it, or <see langword="null"/> when the host
	/// cannot or will not show it. The callback opens the document when no editor shows it and makes it the active one.
	/// </summary>
	/// <remarks>
	/// The commands call it on the thread of the editors, and only for a document inside the workspace roots of the options.
	/// </remarks>
	public required Func<DocumentUri, CancellationToken, Task<IEditorNavigationTarget?>> OpenDocumentAsync { get; init; }

	/// <summary>
	/// Runs the editor command with an id and returns whether the host has such a command, or <see langword="null"/> to leave out the command
	/// that runs an editor command by id.
	/// </summary>
	/// <remarks>
	/// The host decides which ids an agent may run, because the callback is the only way the command reaches an editor action.
	/// </remarks>
	public Func<string, CancellationToken, Task<bool>>? RunEditorCommandAsync { get; init; }
}
