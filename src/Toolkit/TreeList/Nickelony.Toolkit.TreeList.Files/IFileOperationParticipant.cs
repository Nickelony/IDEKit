namespace Nickelony.Toolkit.TreeList.Files;

/// <summary>
/// Takes part in each step of a file operation, so a document store can follow a rename or refuse a delete without a dependency on this package.
/// </summary>
/// <remarks>
/// <para>
/// A participant of an editor host vetoes the delete of a file with unsaved changes, applies the edits a language server offers before a rename,
/// re-keys the open documents after a move and closes them after a delete. With no participant, an operation is a plain file operation.
/// Participants run in the order they were registered and one step at a time.
/// </para>
/// <para>
/// A participant that wants the unsaved content of a copy reads it through the host's own document store, which the package does not know.
/// </para>
/// </remarks>
public interface IFileOperationParticipant
{
	/// <summary>Runs before a step changes the disk.</summary>
	/// <param name="operationStep">The step about to run.</param>
	/// <param name="cancellationToken">A token that can cancel the operation.</param>
	/// <returns>The reason to refuse the step, or <see langword="null"/> to let it run. A refused step stops the operation.</returns>
	ValueTask<string?> PrepareAsync(FileOperationStep operationStep, CancellationToken cancellationToken);

	/// <summary>Runs after a step changed the disk.</summary>
	/// <param name="operationStep">The step that ran.</param>
	/// <param name="cancellationToken">A token that can cancel the operation.</param>
	ValueTask CompleteAsync(FileOperationStep operationStep, CancellationToken cancellationToken);

	/// <summary>Runs when a step that <see cref="PrepareAsync"/> accepted failed, so the participant rolls back what it prepared.</summary>
	/// <param name="operationStep">The step that failed.</param>
	/// <param name="failure">Why it failed.</param>
	/// <param name="cancellationToken">A token that can cancel the operation.</param>
	ValueTask FailedAsync(FileOperationStep operationStep, Exception failure, CancellationToken cancellationToken);
}
