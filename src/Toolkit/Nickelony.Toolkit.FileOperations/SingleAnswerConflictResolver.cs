namespace Nickelony.Toolkit.FileOperations;

/// <summary>Answers every conflict of a move or a copy with the one policy that a callback chooses.</summary>
/// <remarks>
/// <para>
/// The usual resolver asks the user once and applies the answer to every conflict. This one calls the callback
/// once with all the conflicts and returns that policy once for each of them, so the list has the length
/// that <see cref="IFileConflictResolver"/> demands; a resolver that builds the list by hand and gets its length wrong
/// cancels the operation without a word. A host that answers each conflict
/// on its own implements <see cref="IFileConflictResolver"/> itself.
/// </para>
/// </remarks>
public sealed class SingleAnswerConflictResolver : IFileConflictResolver
{
	private readonly Func<IReadOnlyList<FileConflict>, CancellationToken, Task<FileConflictPolicy>> _askAsync;

	/// <summary>Creates a resolver that asks a callback once for all the conflicts of an operation.</summary>
	/// <param name="askAsync">
	/// Chooses the one policy for all the conflicts it is given, which are at least one;
	/// <see cref="FileConflictPolicy.Cancel"/> cancels the operation. The service calls it on the thread of its caller
	/// before it changes anything, so it may show a dialog.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="askAsync"/> is <see langword="null"/>.</exception>
	public SingleAnswerConflictResolver(Func<IReadOnlyList<FileConflict>, CancellationToken, Task<FileConflictPolicy>> askAsync)
	{
		ArgumentNullException.ThrowIfNull(askAsync);
		_askAsync = askAsync;
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="conflicts"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The callback runs on the thread that calls this method, before the first await, and its answer is returned
	/// once for each conflict. A list with no conflict is answered with an empty list, and the callback is not asked.
	/// </remarks>
	public async Task<IReadOnlyList<FileConflictPolicy>> ResolveAsync(IReadOnlyList<FileConflict> conflicts, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(conflicts);

		if (conflicts.Count == 0)
			return [];

		FileConflictPolicy answer = await _askAsync(conflicts, cancellationToken).ConfigureAwait(false);
		var answers = new FileConflictPolicy[conflicts.Count];

		Array.Fill(answers, answer);

		return answers;
	}
}
