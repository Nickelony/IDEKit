namespace Nickelony.Toolkit.Commands;

/// <summary>
/// The complete input of one batch: the command runs to make in order, as one undo step that is kept whole or not
/// at all.
/// </summary>
/// <remarks>
/// <see cref="CommandRunner.RunBatchAsync(CommandBatchRequest, CancellationToken)"/> runs it. Two requests are equal
/// only when they are the same instance, because the list of runs compares by reference.
/// </remarks>
public sealed record CommandBatchRequest
{
	/// <param name="runs">The runs, which the runner makes in this order; the request copies the list.</param>
	/// <exception cref="ArgumentNullException"><paramref name="runs"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="runs"/> is empty or holds <see langword="null"/>.</exception>
	public CommandBatchRequest(IReadOnlyList<CommandRunRequest> runs)
	{
		ArgumentNullException.ThrowIfNull(runs);

		if (runs.Count == 0)
			throw new ArgumentException("A batch needs at least one run.", nameof(runs));

		if (runs.Any(run => run is null))
			throw new ArgumentException("A batch cannot hold a null run.", nameof(runs));

		Runs = Array.AsReadOnly([.. runs]);
	}

	/// <summary>The runs, in the order the runner makes them.</summary>
	public IReadOnlyList<CommandRunRequest> Runs { get; }

	/// <summary>
	/// The name of the undo step of the batch, which a host shows as "Undo {Title}", or <see langword="null"/> to name it
	/// after its commands.
	/// </summary>
	/// <remarks>
	/// A title that is empty or only whitespace counts as none. Without a title, the step takes the title of its one
	/// action, or the title of the first action and the number of the other actions, such as <c>Rotate rooms and 2 more</c>
	/// (an example), because a query changes nothing that the step holds. A batch of queries alone is named after them.
	/// </remarks>
	public string? Title { get; init; }

	/// <summary>
	/// Whether to take the batch back once every run completed, so the caller reads what the runs answered and nothing
	/// is kept; defaults to <see langword="false"/>.
	/// </summary>
	/// <remarks>
	/// A preview runs the handlers for real, so it undoes only what the undo step holds. A change outside it, such as
	/// a file that a command saved or a message it sent, stays.
	/// </remarks>
	public bool Preview { get; init; }
}
