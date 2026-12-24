using Nickelony.Toolkit.Commands;

namespace Nickelony.Toolkit.Undo.Commands;

/// <summary>
/// Creates a command whose handler returns the answer with the entry that takes its change back, and records the entry
/// in the group of the run.
/// </summary>
/// <remarks>
/// An agent that runs the command sees only the typed answer. The entry stays two-directional, so the history can redo
/// what the command did.
/// </remarks>
public static class UndoableCommandFactory
{
	/// <summary>Creates a command with arguments whose handler also answers the entry that undoes it.</summary>
	/// <typeparam name="TArguments">The arguments, bound from JSON.</typeparam>
	/// <typeparam name="TResult">The answer, serialized to JSON.</typeparam>
	/// <param name="id">The id of the command.</param>
	/// <param name="kind">The kind of the command.</param>
	/// <param name="history">
	/// The history that records the entry; the entry joins the group of the run when one is open.
	/// </param>
	/// <param name="handlerAsync">
	/// Does the change and answers with the result and the entry; the entry may be <see langword="null"/>
	/// when nothing changed.
	/// </param>
	/// <returns>The descriptor.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="history"/> or <paramref name="handlerAsync"/> is <see langword="null"/>.
	/// </exception>
	public static CommandDescriptor Create<TArguments, TResult>(
		string id,
		CommandKind kind,
		UndoHistory history,
		Func<TArguments, CommandContext, CancellationToken, Task<UndoableAnswer<TResult>>> handlerAsync
	)
	{
		ArgumentNullException.ThrowIfNull(history);
		ArgumentNullException.ThrowIfNull(handlerAsync);

		return CommandDescriptor.Create<TArguments, TResult>(
			id,
			kind,

			async (arguments, context, cancellationToken) =>
			{
				// The history asks the entries before the new one to merge where it is recorded, so the wait comes back to the thread of the command.
				UndoableAnswer<TResult> answer = await handlerAsync(arguments, context, cancellationToken).ConfigureAwait(true);

				if (answer.Entry is not null)
					history.Record(answer.Entry);

				return answer.Result;
			}
		);
	}
}
