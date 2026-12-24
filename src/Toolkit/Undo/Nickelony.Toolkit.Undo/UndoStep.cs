namespace Nickelony.Toolkit.Undo;

/// <summary>
/// One step of a history, as <see cref="UndoHistory.UndoSteps"/> lists it: what it did, who made it and what it changed.
/// </summary>
/// <remarks>
/// <para>
/// The object stands for the step as long as a list holds it, so a host compares two steps by reference and hands one
/// back to <see cref="UndoHistory.UndoAsync(UndoStep, CancellationToken)"/> or
/// <see cref="UndoHistory.RedoAsync(UndoStep, CancellationToken)"/>. A step that sits on several histories has an
/// object of its own in each of them, whose <see cref="History"/> names that history.
/// </para>
/// <para>
/// A group, a capture or a block that is still open is no step of a list, and <see cref="IsInProgress"/> tells it apart where
/// it stands in the way of a call. The members are safe to call from any thread.
/// </para>
/// </remarks>
public sealed class UndoStep
{
	private const int MaxNamedParts = 3;

	private readonly UndoStepList _list;
	private string _description;
	private UndoPlaces _places;
	private string? _partWithoutUndo;

	internal UndoStep(UndoStepList list, UndoNode? node, string description, IReadOnlyList<string?> authors, UndoPlaces places)
	{
		_list = list;
		_description = description;
		_places = places;

		Node = node;
		IsInProgress = node is null;

		Authors = authors;
	}

	/// <summary>The history that lists the step.</summary>
	public UndoHistory History => _list.History;

	/// <summary>
	/// The text of the step, such as "Rename symbol", which a host shows as "Undo Rename symbol"; for steps that joined,
	/// their texts with a comma between them, each text once.
	/// </summary>
	/// <remarks>An entry that merges into the step can change the text of the older one.</remarks>
	public string Description
	{
		get => Volatile.Read(ref _description);
		internal set => Volatile.Write(ref _description, value);
	}

	/// <summary>
	/// Who made the step: one author, or several when their steps joined, with <see langword="null"/> for the author that
	/// has no name.
	/// </summary>
	/// <remarks>
	/// The list is never empty. <see cref="IUndoEntry.Author"/> says what an author is and where the author of a step comes
	/// from.
	/// </remarks>
	public IReadOnlyList<string?> Authors { get; }

	/// <summary>What the step changed in <see cref="History"/>.</summary>
	/// <remarks>
	/// <see cref="UndoPlaces.IsEverything"/> shows a step whose entry named no place. An entry that merges into the step
	/// adds its places.
	/// </remarks>
	public UndoPlaces Places
	{
		get => Volatile.Read(ref _places);
		internal set => Volatile.Write(ref _places, value);
	}

	/// <summary>
	/// What the action of the step also did that no undo takes back, such as "a permanent delete", or <see langword="null"/>
	/// when the undo takes back everything.
	/// </summary>
	/// <remarks>
	/// It names each <see cref="UndoHistory.RecordBarrier(string)"/> of the group of the step, and each entry that answered at
	/// an undo that it is <see cref="UndoReadiness.Obsolete"/>, with commas between them, and only counts those after the
	/// third. The undo of such a step ends as <see cref="UndoOutcome.Incomplete"/>. A host can say so before it, next to the
	/// text of the step.
	/// </remarks>
	public string? PartWithoutUndo
	{
		get => Volatile.Read(ref _partWithoutUndo);
		internal set => Volatile.Write(ref _partWithoutUndo, value);
	}

	/// <summary>
	/// Whether the step can be done again after its undo, as each of its entries says with <see cref="IUndoEntry.CanRedo"/>, so
	/// a host can warn before an undo that nothing brings back.
	/// </summary>
	/// <remarks>
	/// It is <see langword="false"/> too for a step in which one author recorded inside the open capture of another one,
	/// because nobody knows the state between the two, for a change in progress and once the step left its history. The
	/// getter asks the entries on the calling thread. One that throws counts as <see langword="false"/>, and
	/// <c>reportFault</c> of the tracker receives the exception.
	/// </remarks>
	public bool CanRedo => History.Tracker.CanRedo(this);

	/// <summary>
	/// Whether the change is still going on, as an open group, an open capture and a <see cref="UndoHistory.BlockUndo"/> are,
	/// so it ends by itself and cannot be undone yet.
	/// </summary>
	public bool IsInProgress { get; }

	/// <summary>
	/// Whether the history refuses to undo the step from now on, because a change that no step describes any more lies over
	/// it, which its entries would write over without a look.
	/// </summary>
	/// <remarks>
	/// <see cref="UndoHistory.ClearOwnEntries"/> leaves such a change, as <see cref="IUndoEntry.ChecksContent"/> describes.
	/// The step stays <see cref="UndoHistory.NextUndo"/> and holds up the steps under it, so a host offers
	/// <see cref="UndoHistory.UndoHereOnlyAsync"/> for its part in another history, or <see cref="UndoHistory.Discard"/>. It
	/// is <see langword="false"/> for an undone step, because one that could never be done again leaves the list, and once
	/// the step left its history.
	/// </remarks>
	public bool IsPermanentlyRefused => History.Tracker.IsPermanentlyRefused(this);

	/// <summary>
	/// Whether the last undo of the step was refused, whoever asked for it and in whichever of its histories, so a host offers
	/// <see cref="UndoHistory.UndoHereOnlyAsync"/> and <see cref="UndoHistory.Discard"/> beside another try.
	/// </summary>
	/// <remarks>
	/// Any other end of a run of the step makes it <see langword="false"/> again, and so does a newer step that lies over it
	/// or has an author in common with it. What other authors do at other places does not.
	/// <see cref="UndoTracker.RunCompleted"/> tells of each refusal, which changes no history.
	/// </remarks>
	public bool WasRefused => History.Tracker.WasRefused(this);

	/// <summary>
	/// What the lists hold for the step, which the lock of the tracker guards, or <see langword="null"/> for a change in
	/// progress and once the step left.
	/// </summary>
	internal UndoNode? Node { get; set; }

	/// <summary>
	/// Finds what has to happen first now: before an undo of the step while it is done, and before its redo while it is
	/// undone.
	/// </summary>
	/// <returns>
	/// The step to undo or to redo first, in whose way nothing lies itself, or a change in progress to wait for, whose
	/// <see cref="History"/> says where; <see langword="null"/> when nothing is in the way, when the step left its
	/// history and when it <see cref="IsPermanentlyRefused"/> itself. A step in the way that
	/// <see cref="IsPermanentlyRefused"/> comes before anything that lies in its own way.
	/// </returns>
	/// <remarks>
	/// The answer can change with the next record, so a menu stays enabled and explains the refusal when it comes.
	/// </remarks>
	public UndoStep? FindBlockingStep() => History.Tracker.FindBlockingStep(this);

	/// <summary>Says what a user does first about this step, which lies in the way of another one.</summary>
	/// <param name="node">The step that is to run.</param>
	/// <param name="from">
	/// The history that the user looks at, whose name says nothing new, or <see langword="null"/> for a group that is taken
	/// back, which is asked for in no history.
	/// </param>
	internal string ExplainWay(UndoNode node, UndoHistory? from)
	{
		// A host with one author names none, so its message has none either.
		string by = Authors is [null] ? string.Empty : $" by {NameAuthors(Authors)}";

		string step = $"'{Description}'{by}{NamePlaceOf(History)}";

		if (IsInProgress)
			return $"{step} is still going on, so '{node.Description}' cannot be {(node.IsDone ? "undone" : "redone")} yet.";

		// Nobody can undo that one first, so the message says why instead of sending the user there.
		if (Node?.ForgottenIn is { } forgetful)
			return $"{step} came after '{node.Description}' and {ExplainForgotten(NamePlaceOf(forgetful))}";

		return Node switch
		{
			{ IsDone: false } => $"Redo {step} first; '{node.Description}' was made after it.",
			{ } over when !over.LiesOver(node) => $"Undo {step} first; it came after others that came after '{node.Description}'.",
			_ => $"Undo {step} first; it came after '{node.Description}'.",
		};

		string NamePlaceOf(UndoHistory history) =>
			from is not null || history.DisplayName is not null ? NameHistory(history, from)
			: node.IsSpanning ? " in one of its histories"
			: string.Empty;
	}

	/// <summary>Says why a step under a forgotten one cannot be undone, as the end of a sentence about the step.</summary>
	/// <param name="there">Where the forgotten change is, as <see cref="NameHistory"/> says it.</param>
	internal static string ExplainForgotten(string there) =>
		$"cannot be undone, because it would write over a later change{there} that has no step any more.";

	/// <summary>Names where something is for a message, which is nothing for the history that the user looks at.</summary>
	internal static string NameHistory(UndoHistory history, UndoHistory? from) =>
		history == from ? string.Empty
		: history.DisplayName is { } name ? $" in '{name}'"
		: " in another history";

	/// <summary>Names parts of an action for a message, each text once and no more than a user reads.</summary>
	internal static string NameParts(IEnumerable<string> descriptions)
	{
		string[] names = [.. descriptions.Distinct()];
		string shown = string.Join(", ", names.Take(MaxNamedParts));

		return names.Length > MaxNamedParts ? $"{shown} and {names.Length - MaxNamedParts} more" : shown;
	}

	/// <summary>Names authors for a message, also the one who has no name.</summary>
	internal static string NameAuthors(IEnumerable<string?> authors) =>
		string.Join(" and ", authors.Select(author => author is null ? "the author without a name" : $"'{author}'"));
}
