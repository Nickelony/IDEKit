namespace Nickelony.Toolkit.FileOperations;

/// <summary>
/// Takes part in each step of a file operation, so a document store can follow a rename or refuse a delete
/// without a dependency on this package.
/// </summary>
/// <remarks>
/// <para>
/// A participant of an editor host does three things:
/// </para>
/// <list type="bullet">
/// <item><description>It vetoes the delete of a file with unsaved changes.</description></item>
/// <item><description>It applies the edits that a language server offers before a rename.</description></item>
/// <item><description>It re-keys the open documents after a move and closes them after a delete.</description></item>
/// </list>
/// <para>
/// With no participant, an operation is a plain file operation. A delete into the trash
/// is a <see cref="FileOperationStepKind.Delete"/> step with <see cref="FileOperationStep.ToTrash"/> set, so a
/// participant that follows deletes follows it too, and the undo of that delete is a
/// <see cref="FileOperationStepKind.Restore"/> step. The members run on a pool thread, never on the thread that called
/// the service, so a participant marshals to the UI thread to touch an object of it. A participant that wants the
/// unsaved content of a copy reads it through the host's own document store, which the package does not know.
/// </para>
/// <para>
/// A service runs one operation at a time, and the undo and the redo of its entries wait for it too, so a participant
/// is called by one operation at a time and needs no lock against the operations of that service. Only
/// <see cref="CheckAsync"/>, which an undo or a redo asks before it runs, can be called while another operation runs. A
/// participant that two services share is called by both at once. A member does not start an operation, an undo or a redo
/// of the same service and wait for it, because the call would wait for the run the member is in: the service throws
/// <see cref="InvalidOperationException"/> for an operation and refuses an undo or a redo.
/// An undo or a redo of the same service that a member starts and does not await is refused at once when the member
/// runs inside an undo or a redo, and when it runs inside an operation it is checked only when its entry runs, so it is
/// refused while the run lasts and runs after the run ends.
/// </para>
/// <para>
/// A participant that throws from <see cref="PrepareAsync"/> refuses the step with the message of the exception.
/// One that throws from <see cref="CompleteAsync"/> ends the operation after that step, which stays in the result
/// and the undo history because it ran.
/// </para>
/// <para>
/// The package <c>Nickelony.CodeKit.Documents.Views.FileOperations</c>
/// supplies a participant for a host with a <c>Nickelony.CodeKit.Documents</c> store. The
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/FileOperationsGuide.md#participants">file operations guide</see>
/// covers the order of the steps and the document store that a host connects.
/// </para>
/// <para>
/// Members added after 1.0 arrive as default interface members, so a participant that the host wrote keeps compiling.
/// </para>
/// </remarks>
public interface IFileOperationParticipant
{
	/// <summary>Tells why a step of an undo or a redo would be refused, and changes no file.</summary>
	/// <param name="operationStep">The step that may run.</param>
	/// <param name="files">What the changes that run before the step will leave.</param>
	/// <param name="cancellationToken">A token that can cancel the undo or the redo.</param>
	/// <returns>The reason, or <see langword="null"/> when nothing is known against the step.</returns>
	/// <remarks>
	/// An undo asks for each of its steps before the first one runs, so a refusal leaves everything as it was. One that
	/// <see cref="PrepareAsync"/> gives for the first time stops the undo in the middle, and then a copy that is deleted
	/// already does not come back when its original changed since. The service does not ask when an entry of another kind,
	/// which does not tell what it leaves, runs first.
	/// </remarks>
	ValueTask<string?> CheckAsync(FileOperationStep operationStep, FileForecast files, CancellationToken cancellationToken) => new((string?)null);

	/// <summary>Runs before a step changes the disk.</summary>
	/// <param name="operationStep">The step about to run.</param>
	/// <param name="cancellationToken">A token that can cancel the operation.</param>
	/// <returns>
	/// The reason to refuse the step, or <see langword="null"/> to let it run. A refused step stops the operation.
	/// </returns>
	ValueTask<string?> PrepareAsync(FileOperationStep operationStep, CancellationToken cancellationToken);

	/// <summary>Runs after a step changed the disk.</summary>
	/// <param name="operationStep">The step that ran.</param>
	/// <param name="cancellationToken">A token that can cancel the operation.</param>
	ValueTask CompleteAsync(FileOperationStep operationStep, CancellationToken cancellationToken);

	/// <summary>
	/// Runs when a step that <see cref="PrepareAsync"/> accepted does not run, so the participant rolls
	/// back what it prepared.
	/// </summary>
	/// <param name="operationStep">The step that did not run.</param>
	/// <param name="failure">
	/// Why it did not run: the failure of the step, the exception of a participant, or an exception that carries
	/// the reason another participant refused the step with.
	/// </param>
	/// <param name="cancellationToken">
	/// A token that is never canceled, so the rollback can finish after a canceled operation.
	/// </param>
	ValueTask RollbackAsync(FileOperationStep operationStep, Exception failure, CancellationToken cancellationToken);
}
