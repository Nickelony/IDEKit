namespace Nickelony.Toolkit.Commands;

/// <summary>
/// The open undo step of a batch, which the host opens for <see cref="CommandRunner.RunBatchAsync(CommandBatchRequest, CancellationToken)"/>
/// and the runner keeps or takes back as one.
/// </summary>
/// <remarks>
/// <para>
/// Every change that the runs of the batch record while the handle is open joins the step, as the changes of one run
/// join the group that <see cref="CommandRunnerOptions.BeginUndoGroup"/> opens. The runner disposes the handle once when
/// the batch ends, which keeps the step, and calls <see cref="RevertAsync"/> before the disposal when it takes the batch
/// back, so a disposal after a revert keeps nothing.
/// </para>
/// <para>
/// The runner calls both members on the thread that runs handlers, in the execution context in which the host opened
/// the handle, so a host whose step is an ambient value, such as the group of <c>Nickelony.Toolkit.Undo</c>, sees it.
/// </para>
/// <para>
/// Members added after 1.0 arrive as default interface members, so an implementation keeps compiling.
/// </para>
/// </remarks>
public interface ICommandUndoHandle : IDisposable
{
	/// <summary>
	/// Undoes every change that joined the step, newest first, and closes it without leaving a step to undo or to redo.
	/// </summary>
	/// <param name="cancellationToken">A token that can cancel the revert before it changes anything.</param>
	/// <returns>A task that completes once the changes are undone.</returns>
	/// <exception cref="CommandUndoRefusedException">
	/// The step refused to undo the changes and changed nothing, so it keeps what it holds as its disposal would.
	/// </exception>
	/// <exception cref="CommandUndoIncompleteException">
	/// The step undid only the changes it still held, or none, because the history dropped the others, which stay with no
	/// step to undo them.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The changes could not be undone, such as when an undo failed halfway. The message says why and what became of
	/// them.
	/// </exception>
	/// <remarks>
	/// The runner passes <see cref="CancellationToken.None"/>, because a batch half taken back is worse than one
	/// taken back, and reports an exception of the revert in the <see cref="CommandBatchResult"/>.
	/// </remarks>
	ValueTask RevertAsync(CancellationToken cancellationToken);
}
