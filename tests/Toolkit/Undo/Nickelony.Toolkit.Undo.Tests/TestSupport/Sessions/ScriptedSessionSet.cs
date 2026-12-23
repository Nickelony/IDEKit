namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// Every session that a few calls can make in a given number of steps, so no short order of these calls stays untried.
/// </summary>
/// <param name="Start">The calls that come first in each session.</param>
/// <param name="Calls">The calls of which each step takes one.</param>
internal sealed record ScriptedSessionSet(IReadOnlyList<ScriptedCall> Start, IReadOnlyList<ScriptedCall> Calls)
{
	private static readonly UndoPlaces s_wall = UndoPlaces.Of("r1/a");
	private static readonly UndoPlaces s_floor = UndoPlaces.Of("r1/b");

	private static readonly ScriptedCall s_undo = new(ScriptedCallKind.Undo);
	private static readonly ScriptedCall s_redo = new(ScriptedCallKind.Redo);
	private static readonly ScriptedCall s_save = new(ScriptedCallKind.Save);

	/// <summary>Two authors on two places, with merges, a barrier and a discard.</summary>
	public static ScriptedSessionSet Authors { get; } = new(
		[],
		[
			Record("ada", s_wall),
			Record("grace", s_wall),
			Record("ada", s_floor) with { MergeKey = "k" },
			Record("ada", UndoPlaces.Everything) with { MergeKey = "k" },
			s_undo,
			s_redo,
			new(ScriptedCallKind.UndoOwn),
			new(ScriptedCallKind.RedoOwn),
			new(ScriptedCallKind.UndoOwn) { Author = "grace" },
			s_save,
			new(ScriptedCallKind.Barrier) { Places = s_wall },
			new(ScriptedCallKind.Discard) { StepIndex = 1 },
		]
	);

	/// <summary>A group and a capture that are open while others record.</summary>
	public static ScriptedSessionSet ChangesInProgress { get; } = new(
		[],
		[
			Record("ada", s_wall),
			Record("grace", s_wall),
			new(ScriptedCallKind.BeginGroup) { Slot = "G" },
			Record("ada", s_wall) with { Slot = "G" },
			new(ScriptedCallKind.CloseGroup) { Slot = "G" },
			new(ScriptedCallKind.RevertGroup) { Slot = "G" },
			new(ScriptedCallKind.BeginCapture) { Author = "grace", Places = s_wall, Slot = "C" },
			new(ScriptedCallKind.CommitCapture) { Slot = "C" },
			new(ScriptedCallKind.DropCapture) { Slot = "C" },
			new(ScriptedCallKind.DropCapture) { Slot = "C", IsAlternative = true },
			s_undo,
			s_save,
			new(ScriptedCallKind.Barrier) { Places = s_wall },
		]
	);

	/// <summary>
	/// Groups that open inside another one, for its author and for another author, and end before it or after it.
	/// </summary>
	public static ScriptedSessionSet NestedGroups { get; } = new(
		[new(ScriptedCallKind.BeginGroup) { Slot = "G" }],
		[
			new(ScriptedCallKind.BeginGroup) { Slot = "H", Group = "G", Places = s_wall, IsAlternative = true },
			new(ScriptedCallKind.BeginGroup) { Slot = "H", Group = "G", Places = s_wall, IsAlternative = true, Author = "grace" },
			new(ScriptedCallKind.BeginGroup) { Slot = "K", Places = s_wall, IsAlternative = true },
			Record("ada", s_wall) with { Slot = "G" },
			Record("ada", s_wall) with { Slot = "H" },
			new(ScriptedCallKind.CloseGroup) { Slot = "G" },
			new(ScriptedCallKind.CloseGroup) { Slot = "H" },
			new(ScriptedCallKind.RevertGroup) { Slot = "G" },
			new(ScriptedCallKind.RevertGroup) { Slot = "H" },
			s_undo,
			s_save,
		]
	);

	/// <summary>A save that is on its way while others change the document.</summary>
	public static ScriptedSessionSet Saves { get; } = new(
		[Record("ada", s_wall)],
		[
			new(ScriptedCallKind.BeginSave),
			new(ScriptedCallKind.ReadSave),
			new(ScriptedCallKind.ReadSave) { IsAlternative = true },
			new(ScriptedCallKind.EndSave),
			new(ScriptedCallKind.EndSave) { IsAlternative = true },
			Record("ada", s_wall) with { MergeKey = "k" },
			new(ScriptedCallKind.Amend),
			new(ScriptedCallKind.Barrier) { Places = s_floor },
			s_undo,
			s_redo,
			s_save,
		]
	);

	/// <summary>
	/// Captures that begin and end while a save copies the document, and a document that is replaced meanwhile.
	/// </summary>
	public static ScriptedSessionSet SavesBesideCaptures { get; } = new(
		[new(ScriptedCallKind.BeginSave), new(ScriptedCallKind.BeginCapture) { Author = "grace", Places = s_wall, Slot = "C" }],
		[
			new(ScriptedCallKind.CopySave),
			new(ScriptedCallKind.ReadSave) { IsAlternative = true },
			new(ScriptedCallKind.EndSave),
			new(ScriptedCallKind.BeginCapture) { Author = "grace", Places = s_wall, Slot = "C" },
			new(ScriptedCallKind.DropCapture) { Slot = "C" },
			new(ScriptedCallKind.Clear),
			new(ScriptedCallKind.Clear) { StepIndex = 1 },
			new(ScriptedCallKind.Clear) { IsAlternative = true },
			new(ScriptedCallKind.BeginSave),
		]
	);

	/// <summary>What another flow does while a capture reads its state.</summary>
	public static ScriptedSessionSet WhileACaptureReads { get; } = new(
		[],
		[
			Record("ada", s_wall),
			new(ScriptedCallKind.CommitCapture) { Slot = "C" },
			new(ScriptedCallKind.DropCapture) { Slot = "C" },
			new(ScriptedCallKind.DropCapture) { Slot = "D" },
			s_undo,
			.. WhileReadingCalls().Select(call => new ScriptedCall(ScriptedCallKind.BeginCapture) { Places = s_wall, Slot = "C", During = call }),
		]
	);

	/// <summary>Steps of two histories and of each of them.</summary>
	public static ScriptedSessionSet TwoHistories { get; } = new(
		[],
		[
			Record("ada", s_wall),
			Record("ada", s_wall) with { History = 1 },
			new(ScriptedCallKind.RecordSpanning) { Places = s_wall },
			new(ScriptedCallKind.BeginGroup) { Slot = "G" },
			Record("grace", s_wall) with { Slot = "G" },
			Record("grace", s_wall) with { Slot = "G", History = 1 },
			new(ScriptedCallKind.CloseGroup) { Slot = "G" },
			s_undo,
			s_redo,
			new(ScriptedCallKind.UndoHereOnly),
			s_save with { History = 1 },
			new(ScriptedCallKind.Clear) { History = 1 },
		]
	);

	/// <summary>Steps of a history and of another one that keeps none, which others change under them.</summary>
	public static ScriptedSessionSet OneHistoryWithoutSteps { get; } = new(
		[],
		[
			Record("ada", s_wall) with { History = 1 },
			new(ScriptedCallKind.RecordSpanning) { Places = s_wall },
			new(ScriptedCallKind.RecordSpanning) { Places = s_floor, Author = "grace" },
			new(ScriptedCallKind.BeginGroup) { Slot = "G" },
			Record("ada", s_wall) with { Slot = "G", History = 1 },
			new(ScriptedCallKind.RecordSpanning) { Places = s_wall, Slot = "G" },
			new(ScriptedCallKind.RevertGroup) { Slot = "G" },
			s_undo,
			s_redo,
			s_save with { History = 1 },
			new(ScriptedCallKind.Barrier) { Places = s_wall, History = 1 },
		]
	)
	{
		IsOtherOff = true,
	};

	/// <summary>
	/// What becomes of a step of two histories that is undone in one of them, while the changes of an open group lie over the
	/// rest and under it, and each author keeps one step.
	/// </summary>
	public static ScriptedSessionSet CutSteps { get; } = new(
		[
			new(ScriptedCallKind.BeginGroup) { Slot = "G" },
			new(ScriptedCallKind.BeginGroup) { Slot = "H", Author = "grace" },
			Record("ada", s_wall) with { Slot = "G" },
			Record("ada", s_wall) with { Slot = "G", History = 1 },
			Record("grace", s_floor) with { Slot = "H", History = 1 },
			Record("ada", s_floor) with { Slot = "G", History = 1 },
			Record("grace", s_wall) with { Slot = "H", History = 1 },
			new(ScriptedCallKind.CloseGroup) { Slot = "G" },
		],
		[
			new(ScriptedCallKind.UndoHereOnly),
			new(ScriptedCallKind.UndoHereOnly) { History = 1 },
			new(ScriptedCallKind.CloseGroup) { Slot = "H" },
			Record("ada", s_wall) with { History = 1 },
			s_undo,
			s_undo with { History = 1 },
			s_redo,
			s_redo with { History = 1 },
			.. DuringACutCalls().SelectMany(call => Enumerable.Range(0, 3).Select(delay => new ScriptedCall(ScriptedCallKind.UndoHereOnly) { During = call with { Delay = delay } })),
		]
	)
	{
		Options = new UndoHistoryOptions { MaxDepth = 1 },
	};

	/// <summary>What another flow does at each moment of the undo and the redo of a step with two changes.</summary>
	public static ScriptedSessionSet DuringARun { get; } = new(
		[
			new(ScriptedCallKind.BeginGroup) { Slot = "G" },
			Record("ada", s_wall) with { Slot = "G" },
			Record("ada", s_floor) with { Slot = "G" },
			new(ScriptedCallKind.CloseGroup) { Slot = "G" },
		],
		[
			s_undo,
			s_redo,
			Record("grace", s_wall),
			.. DuringCalls().SelectMany(call => Enumerable.Range(0, 5).SelectMany(delay => new[] { s_undo, s_redo }.Select(run => run with { During = call with { Delay = delay } }))),
		]
	);

	private UndoHistoryOptions Options { get; init; } = UndoHistoryOptions.Default;

	/// <summary>Whether the second history keeps no steps.</summary>
	private bool IsOtherOff { get; init; }

	public int CountOf(int length) => (int)Math.Pow(Calls.Count, length);

	/// <summary>Makes one session of the set.</summary>
	/// <param name="index">The number of the session, whose digits choose the call of each step.</param>
	/// <param name="length">The number of steps after the start.</param>
	public ScriptedSession Create(int index, int length)
	{
		List<ScriptedCall> calls = [.. Start];

		for (int step = 0; step < length; step++)
		{
			calls.Add(Calls[index % Calls.Count]);
			index /= Calls.Count;
		}

		return new ScriptedSession(Options, calls) { IsOtherOff = IsOtherOff };
	}

	private static IEnumerable<ScriptedCall> DuringCalls() =>
	[
		Record("grace", s_wall),
		Record("ada", s_floor),
		s_save,
		new(ScriptedCallKind.Barrier) { Places = s_wall },
		new(ScriptedCallKind.Discard),
		new(ScriptedCallKind.BeginCapture) { Author = "grace", Places = s_floor, Slot = "C" },
	];

	private static IEnumerable<ScriptedCall> DuringACutCalls() =>
	[
		new(ScriptedCallKind.CloseGroup) { Slot = "H" },
		Record("ada", s_wall) with { History = 1 },
		Record("linus", s_wall) with { History = 1, Next = Record("linus", s_wall) with { History = 1 } },
		s_undo with { History = 1 },
		new(ScriptedCallKind.Barrier) { Places = s_wall, History = 1 },
	];

	private static IEnumerable<ScriptedCall> WhileReadingCalls()
	{
		ScriptedCall begin = new(ScriptedCallKind.BeginCapture) { Author = "grace", Places = s_wall, Slot = "D" };

		return
		[
			Record("grace", s_wall),
			Record("grace", s_wall) with { Delay = 1 },
			new(ScriptedCallKind.Clear) { Delay = 1 },
			new(ScriptedCallKind.Barrier) { Places = s_wall, Delay = 1 },
			s_undo with { Delay = 1 },
			begin,
			begin with { Next = new(ScriptedCallKind.DropCapture) { Slot = "D", Delay = 1 } },
			begin with { Next = new(ScriptedCallKind.DropCapture) { Slot = "D", IsAlternative = true, Delay = 1 } },
			begin with { Next = new(ScriptedCallKind.CommitCapture) { Slot = "D", Delay = 1 } },
		];
	}

	private static ScriptedCall Record(string author, UndoPlaces places) => new(ScriptedCallKind.Record) { Author = author, Places = places };
}
