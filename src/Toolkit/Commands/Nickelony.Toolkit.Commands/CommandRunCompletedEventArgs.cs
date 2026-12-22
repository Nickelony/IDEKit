namespace Nickelony.Toolkit.Commands;

/// <summary>
/// Carries a finished run to the subscribers of <see cref="CommandRunner.CommandRunCompleted"/>: what was asked and how
/// it ended.
/// </summary>
public sealed class CommandRunCompletedEventArgs : EventArgs
{
	/// <param name="request">The request that was run.</param>
	/// <param name="result">How the run ended.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="request"/> or <paramref name="result"/> is <see langword="null"/>.
	/// </exception>
	public CommandRunCompletedEventArgs(CommandRunRequest request, CommandRunResult result)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(result);

		Request = request;
		Result = result;
	}

	/// <summary>The request that was run, which prints to the text form and parses back.</summary>
	public CommandRunRequest Request { get; }

	/// <summary>How the run ended, whatever the outcome.</summary>
	public CommandRunResult Result { get; }

	/// <summary>
	/// The batch that made the run, or <see langword="null"/> for a run of its own.
	/// </summary>
	/// <remarks>
	/// A completed run of a batch is not final: the runner takes it back when the batch is a preview or a later run
	/// does not complete, and the <see cref="CommandBatchResult"/> of the batch says which.
	/// </remarks>
	public CommandBatchRequest? Batch { get; init; }
}
