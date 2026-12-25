namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>What one call of a random session does.</summary>
internal enum ScriptedCallKind
{
	Record,
	RecordSpanning,
	Amend,
	Barrier,
	Undo,
	Redo,
	UndoOwn,
	RedoOwn,
	UndoStep,
	RedoStep,
	UndoHereOnly,
	Discard,
	Save,
	Clear,
	ClearOwnEntries,
	ChangeOutside,
	BeginGroup,
	WaitForGroup,
	StopWaiting,
	CloseGroup,
	RevertGroup,
	BeginCapture,
	CommitCapture,
	DropCapture,
	BeginSave,
	CopySave,
	ReadSave,
	EndSave,
	FollowRefusals,
}

/// <summary>What an entry of a random session does in place of a plain undo and redo.</summary>
internal enum ScriptedFault
{
	None,
	FailsUndo,
	FailsRedo,
	RefusesUndo,
	HasNoRedo,

	/// <summary>The entry is obsolete once it is asked for its undo. It writes nothing, so the document does not tell.</summary>
	IsGoneAtUndo,

	/// <summary>The same for its redo.</summary>
	IsGoneAtRedo,
}

/// <summary>A moment of a call at which other flows make their calls.</summary>
internal enum ScriptedMoment
{
	/// <summary>An entry is asked whether it can run.</summary>
	Check,

	/// <summary>An entry was called and changed nothing yet.</summary>
	BeforeChange,

	/// <summary>An entry changed the document.</summary>
	AfterChange,

	/// <summary>A capture reads the document, before each cell and after the last one.</summary>
	Read,

	/// <summary>An older entry is asked whether it takes in a newer one.</summary>
	Merge,
}

/// <summary>One call of a random session, which prints as a line that a person can follow.</summary>
internal sealed record ScriptedCall(ScriptedCallKind Kind)
{
	public string? Author { get; init; } = "ada";

	/// <summary>The index of the history that receives the call.</summary>
	public int History { get; init; }

	public UndoPlaces Places { get; init; } = UndoPlaces.Everything;

	/// <summary>
	/// The name of the group or the capture that the call opens, ends or records into, or <see langword="null"/> for a call
	/// outside them.
	/// </summary>
	public string? Slot { get; init; }

	/// <summary>
	/// The name of the group that a capture commits into or that a group opens inside of, or <see langword="null"/> for
	/// none.
	/// </summary>
	public string? Group { get; init; }

	/// <summary>The key by which a record merges into the step before it.</summary>
	public string? MergeKey { get; init; }

	public ScriptedFault Fault { get; init; }

	/// <summary>Whether the entry of a record writes nothing, because it will be obsolete.</summary>
	public bool IsEmpty => Fault is ScriptedFault.IsGoneAtUndo or ScriptedFault.IsGoneAtRedo;

	/// <summary>
	/// Whether a group or a capture asks who holds its places before it opens, an undo or a barrier comes from inside the group, a
	/// capture ends without a commit in the middle of its change, a save read the document earlier, or failed, a
	/// history is cleared while the document stays, or the refusals of a redo are followed.
	/// </summary>
	public bool IsAlternative { get; init; }

	/// <summary>Chooses the step of a call that hands one over, counted from the newest.</summary>
	public int StepIndex { get; init; }

	/// <summary>A call that another flow makes while this one goes on.</summary>
	public ScriptedCall? During { get; init; }

	/// <summary>How many moments of the run pass before the call of the other flow.</summary>
	public int Delay { get; init; }

	/// <summary>A call that follows this one while the same run goes on.</summary>
	public ScriptedCall? Next { get; init; }

	/// <summary>Whether the call itself changes the document.</summary>
	public bool IsWriting => Kind
		is ScriptedCallKind.Record
			or ScriptedCallKind.RecordSpanning
			or ScriptedCallKind.Amend
			or ScriptedCallKind.Barrier
			or ScriptedCallKind.CommitCapture
			or ScriptedCallKind.DropCapture
		|| (Kind == ScriptedCallKind.Clear && !IsAlternative);

	public override string ToString() => Next is null ? Describe() : $"{Describe()}, then after {Next.Delay} {Next}";

	private string Describe()
	{
		string where = $"in {"xy"[History]}";
		string who = Author ?? "somebody";
		string into = Slot is null ? string.Empty : $" into {Slot}";
		string extra = (MergeKey is null ? string.Empty : $" with the key {MergeKey}") + (Fault == ScriptedFault.None ? string.Empty : $" ({Fault})");
		string during = During is null ? string.Empty : $", and while it runs after {During.Delay}: {During}";

		return Kind switch
		{
			ScriptedCallKind.Record => $"{who} records {Places} {where}{into}{extra}{during}",
			ScriptedCallKind.RecordSpanning => $"{who} records {Places} in x and y{into}{extra}",
			ScriptedCallKind.Amend => $"{who} goes on with the newest entry {where}{into}",
			ScriptedCallKind.Barrier => $"a barrier at {Places} {where}{(IsAlternative ? into.Replace(" into ", " by ", StringComparison.Ordinal) : string.Empty)}",
			ScriptedCallKind.Undo => $"undo {where}{(IsAlternative ? $" from inside {Slot}" : string.Empty)}{during}",
			ScriptedCallKind.Redo => $"redo {where}{(IsAlternative ? $" from inside {Slot}" : string.Empty)}{during}",
			ScriptedCallKind.UndoOwn => $"{who} undoes the own newest step {where}{during}",
			ScriptedCallKind.RedoOwn => $"{who} redoes the own last step {where}{during}",
			ScriptedCallKind.UndoStep => $"undo of step {StepIndex} {where}{during}",
			ScriptedCallKind.RedoStep => $"redo of step {StepIndex} {where}{during}",
			ScriptedCallKind.UndoHereOnly => $"undo of step {StepIndex} here only {where}{during}",
			ScriptedCallKind.Discard => $"step {StepIndex} is discarded {where}",
			ScriptedCallKind.FollowRefusals => $"{(IsAlternative ? "redo" : "undo")} of step {StepIndex} {where} with whatever each refusal names",
			ScriptedCallKind.BeginGroup => $"{who} opens the group {Slot}{(IsAlternative ? $" at {Places} {where}" : string.Empty)}{(Group is null ? string.Empty : $" inside {Group}")}",
			ScriptedCallKind.WaitForGroup => $"{who} waits for the group {Slot} at {Places} {where}{(Group is null ? string.Empty : $" inside {Group}")}",
			ScriptedCallKind.BeginCapture => $"{who} begins the capture {Slot} at {Places} {where}{(Group is null ? string.Empty : $" for {Group}")}{during}",
			ScriptedCallKind.StopWaiting => $"{who} no longer waits for the group {Slot}",
			ScriptedCallKind.CloseGroup or ScriptedCallKind.RevertGroup or ScriptedCallKind.CommitCapture => $"{Kind} {Slot}{during}",
			ScriptedCallKind.DropCapture => $"the capture {Slot} ends without a commit{(IsAlternative ? string.Empty : " after its change was put back")}",
			ScriptedCallKind.Clear => $"{Kind} {where}{(IsAlternative ? string.Empty : " for another document")}",
			ScriptedCallKind.ReadSave or ScriptedCallKind.EndSave => $"{Kind} {where}{(IsAlternative ? " (alternative)" : string.Empty)}",
			_ => $"{Kind} {where}",
		};
	}
}
