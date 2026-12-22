namespace Nickelony.Toolkit.Undo;

/// <summary>
/// The steps of one author in a history, with an undo and a redo that leave the steps of the others alone.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="UndoHistory.ForAuthor"/> returns it, and a menu that shows "my steps" binds to it in place of the history. A
/// step of another author that touched the same place later lies in the way, so the undo is refused and
/// <see cref="UndoResult.BlockingStep"/> names that step. The history never takes back the step of another author on its
/// own and never skips to an older step of this one, because a person would not know what the key takes back.
/// </para>
/// <para>
/// A step that several authors made together belongs to each of them. It stands on the lists here, and only a call that
/// names no author runs it, such as <see cref="UndoHistory.UndoAsync(CancellationToken)"/>.
/// </para>
/// <para>The members are safe to call from any thread, as those of <see cref="UndoHistory"/> are.</para>
/// </remarks>
public sealed class UndoAuthorHistory
{
	private readonly UndoAuthorKey _author;

	internal UndoAuthorHistory(UndoHistory history, string? author)
	{
		_author = new UndoAuthorKey(author);
		History = history;
	}

	/// <summary>
	/// Raised after the lists of the history changed, a change of another author included, because it can come in the way of
	/// a step here or free one.
	/// </summary>
	/// <remarks>
	/// It is raised after <see cref="UndoHistory.Changed"/>, on the same thread and outside the lock. A handler that throws
	/// is contained and reported to <c>reportFault</c> of the tracker.
	/// </remarks>
	public event EventHandler? Changed;

	/// <summary>The history that holds the steps.</summary>
	public UndoHistory History { get; }

	/// <summary>The author, or <see langword="null"/> for the one that has no name.</summary>
	public string? Author => _author.Name;

	/// <summary>
	/// The step that <see cref="UndoAsync"/> takes back, or <see langword="null"/> when the author has none.
	/// </summary>
	public UndoStep? NextUndo => History.Next(redo: false, _author);

	/// <summary>
	/// The step that <see cref="RedoAsync"/> does again, or <see langword="null"/> when the author has none.
	/// </summary>
	public UndoStep? NextRedo => History.Next(redo: true, _author);

	/// <summary>
	/// The steps of the author that can be undone, in the order in which repeated undo calls take them.
	/// </summary>
	public IReadOnlyList<UndoStep> UndoSteps => History.Steps(redo: false, _author);

	/// <summary>
	/// The steps of the author that can be done again, in the order in which repeated redo calls take them.
	/// </summary>
	public IReadOnlyList<UndoStep> RedoSteps => History.Steps(redo: true, _author);

	/// <summary>Whether a step of the author waits for an undo.</summary>
	/// <remarks>
	/// The step can still have something in its way, which <see cref="UndoStep.FindBlockingStep"/> of <see cref="NextUndo"/>
	/// answers, so a menu stays enabled and explains the refusal.
	/// </remarks>
	public bool CanUndo => NextUndo is not null;

	/// <summary>Whether a step of the author waits for a redo.</summary>
	public bool CanRedo => NextRedo is not null;

	/// <summary>Takes back the newest step of the author, whatever others changed elsewhere since.</summary>
	/// <param name="cancellationToken">A token that can cancel the undo.</param>
	/// <returns>What the call did; it never throws for a token that was canceled.</returns>
	/// <remarks>
	/// The result is <see cref="UndoOutcome.Refused"/> when a later step lies over the step, when a change in progress holds
	/// one of its places, and when the author made it together with others. A call from inside a run is refused as
	/// <see cref="UndoHistory.UndoAsync(CancellationToken)"/> describes.
	/// </remarks>
	public ValueTask<UndoResult> UndoAsync(CancellationToken cancellationToken = default) =>
		History.Tracker.RunAsync(new UndoRunRequest(History, IsRedo: false) { Author = _author }, cancellationToken);

	/// <summary>Does the step of the author that was undone last again.</summary>
	/// <param name="cancellationToken">A token that can cancel the redo.</param>
	/// <returns>What the call did; it never throws for a token that was canceled.</returns>
	/// <remarks>
	/// It is refused in the cases of <see cref="UndoAsync"/>, and when the step lies over an undone step of another author,
	/// which must be redone first.
	/// </remarks>
	public ValueTask<UndoResult> RedoAsync(CancellationToken cancellationToken = default) =>
		History.Tracker.RunAsync(new UndoRunRequest(History, IsRedo: true) { Author = _author }, cancellationToken);

	internal void RaiseChanged()
	{
		if (Changed is not { } subscribers)
			return;

		foreach (EventHandler handler in subscribers.GetInvocationList().Cast<EventHandler>())
			_ = CallbackContainment.TryRun(() => handler(this, EventArgs.Empty), History.Tracker.ReportFault);
	}
}
