namespace Nickelony.Toolkit.Commands;

/// <summary>
/// Carries a run that is about to start its handler to the subscribers of
/// <see cref="CommandRunner.CommandRunStarted"/>.
/// </summary>
public sealed class CommandRunStartedEventArgs : EventArgs
{
	/// <param name="request">The request that is about to run.</param>
	/// <param name="operationId">
	/// The identifier of the operation that tracks the run, or <see langword="null"/> when the runner tracks none.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	public CommandRunStartedEventArgs(CommandRunRequest request, long? operationId)
	{
		ArgumentNullException.ThrowIfNull(request);

		Request = request;
		OperationId = operationId;
	}

	/// <summary>The request that is about to run, which prints to the text form and parses back.</summary>
	public CommandRunRequest Request { get; }

	/// <summary>
	/// The <see cref="OperationSnapshot.Id"/> of the operation that tracks
	/// the run in <see cref="CommandRunnerOptions.OperationTracker"/>, or <see langword="null"/> when the runner tracks
	/// none.
	/// </summary>
	public long? OperationId { get; }
}
