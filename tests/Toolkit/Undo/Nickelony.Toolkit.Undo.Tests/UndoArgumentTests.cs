namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>A wrong argument is refused where the host makes the mistake, and the history stays as it was.</summary>
[TestClass]
public sealed class UndoArgumentTests
{
	private static readonly Action s_do = () => { };
	private static readonly Func<CancellationToken, ValueTask> s_doAsync = _ => ValueTask.CompletedTask;
	private static readonly UndoPlaces s_places = UndoPlaces.Everything;

	private static readonly Dictionary<string, Action<UndoTestHost>> s_missing = new()
	{
		["an entry without an undo"] = _ => UndoEntryFactory.Create("x", null!, s_do),
		["an entry without a redo"] = _ => UndoEntryFactory.Create("x", s_do, null!),
		["an entry without an awaited undo"] = _ => UndoEntryFactory.Create("x", null!, s_doAsync),
		["an entry without an awaited redo"] = _ => UndoEntryFactory.Create("x", s_doAsync, null!),
		["an entry with no redo and no undo"] = _ => UndoEntryFactory.CreateWithoutRedo("x", (Action)null!),
		["an entry with no redo and no awaited undo"] = _ => UndoEntryFactory.CreateWithoutRedo("x", (Func<CancellationToken, ValueTask>)null!),

		["CreateHistory"] = host => host.Tracker.CreateHistory(null!),
		["GetOrCreateHistory"] = host => host.Tracker.GetOrCreateHistory(null!),
		["TryGetHistory"] = host => host.Tracker.TryGetHistory(null!, out _),
		["Rekey from"] = host => host.Tracker.Rekey(null!, "x"),
		["Rekey to"] = host => host.Tracker.Rekey("level", null!),
		["RemoveHistory"] = host => host.Tracker.RemoveHistory(null!),
		["RecordSpanning, entry"] = host => host.Tracker.RecordSpanning(null!, [host.Level]),
		["RecordSpanning, histories"] = host => host.Tracker.RecordSpanning(new RecordingUndoEntry("x"), null!),

		["Record"] = host => host.Level.Record(null!),
		["TryAmendNewest, entry"] = host => host.Level.TryAmendNewest(null!, s_do),
		["TryBeginGroup, places"] = host => host.Level.TryBeginGroup("x", null!, out _, out _),
		["BeginGroupAsync, places"] = host => _ = host.Level.BeginGroupAsync("x", null!),
		["RecordBarrier, places"] = host => host.Level.RecordBarrier("x", null!),
		["Discard, step"] = host => host.Level.Discard(null!, "x"),
		["UndoAsync, step"] = host => _ = host.Level.UndoAsync(null!),
		["RedoAsync, step"] = host => _ = host.Level.RedoAsync(null!),
		["UndoHereOnlyAsync, step"] = host => _ = host.Level.UndoHereOnlyAsync(null!),

		["BeginCapture"] = host => host.Level.BeginCapture<string[]>(null!),
		["BeginCapture, places"] = host => host.Level.BeginCapture(Capture(host) with { Places = null! }),
		["BeginCapture, read"] = host => host.Level.BeginCapture(Capture(host) with { CaptureState = null! }),
		["BeginCapture, write"] = host => host.Level.BeginCapture(Capture(host) with { ApplyState = null! }),
		["TryBeginCapture"] = host => host.Level.TryBeginCapture<string[]>(null!, out _, out _),
		["TryBeginCapture, places"] = host => host.Level.TryBeginCapture(Capture(host) with { Places = null! }, out _, out _),
		["TryBeginCapture, read"] = host => host.Level.TryBeginCapture(Capture(host) with { CaptureState = null! }, out _, out _),
		["TryBeginCapture, write"] = host => host.Level.TryBeginCapture(Capture(host) with { ApplyState = null! }, out _, out _),

		["the event of a step"] = _ => new StepChangedEventArgs(null!, UndoStepChangeKind.Recorded),
		["the event of a run, history"] = _ => new RunCompletedEventArgs(null!, isRedo: false, new UndoResult(UndoOutcome.Applied, null, null)),
		["the event of a run, result"] = host => new RunCompletedEventArgs(host.Level, isRedo: false, null!),
	};

	private static readonly Dictionary<string, Action<UndoTestHost>> s_wrong = new()
	{
		["a blank entry"] = _ => UndoEntryFactory.Create(" ", s_do, s_do),
		["a blank awaited entry"] = _ => UndoEntryFactory.Create(" ", s_doAsync, s_doAsync),
		["a blank entry with no redo"] = _ => UndoEntryFactory.CreateWithoutRedo(" ", s_do),
		["a blank awaited entry with no redo"] = _ => UndoEntryFactory.CreateWithoutRedo(" ", s_doAsync),
		["a blank author of an entry"] = _ => UndoEntryFactory.Create("x", s_do, s_do, author: " "),
		["a blank author of an awaited entry"] = _ => UndoEntryFactory.Create("x", s_doAsync, s_doAsync, author: " "),
		["a blank author of an entry with no redo"] = _ => UndoEntryFactory.CreateWithoutRedo("x", s_do, author: " "),
		["a blank author of an awaited entry with no redo"] = _ => UndoEntryFactory.CreateWithoutRedo("x", s_doAsync, author: " "),

		["an undo that nobody can await"] = _ => UndoEntryFactory.Create("x", undo: async () => await Task.Yield(), redo: s_do),
		["a redo that nobody can await"] = _ => UndoEntryFactory.Create("x", undo: s_do, redo: async () => await Task.Yield()),
		["an undo without a redo that nobody can await"] = _ => UndoEntryFactory.CreateWithoutRedo("x", undo: async () => await Task.Yield()),
		["TryAmendNewest that nobody can await"] = host => host.Level.TryAmendNewest(new RecordingUndoEntry("x"), async () => await Task.Yield()),
		["BeginCapture that nobody can await"] = host =>
			host.Level.BeginCapture(Capture(host) with { ApplyState = async _ => await Task.Yield() }),
		["TryBeginCapture that nobody can await"] = host =>
			host.Level.TryBeginCapture(Capture(host) with { ApplyState = async _ => await Task.Yield() }, out _, out _),

		["BeginGroup"] = host => host.Tracker.BeginGroup(" "),
		["ActiveHistory of another tracker"] = host => host.Tracker.ActiveHistory = new UndoTracker().CreateHistory("x"),
		["RecordSpanning over nothing"] = host => host.Tracker.RecordSpanning(new RecordingUndoEntry("x"), []),
		["RecordSpanning over another tracker"] = host =>
			host.Tracker.RecordSpanning(new RecordingUndoEntry("x"), [host.Level, new UndoTracker().CreateHistory("x")]),

		["TryBeginGroup"] = host => host.Level.TryBeginGroup(" ", s_places, out _, out _),
		["BeginGroupAsync"] = host => _ = host.Level.BeginGroupAsync(" ", s_places),
		["TryBeginSave"] = host => host.Level.TryBeginSave(" ", out _, out _),
		["RecordBarrier"] = host => host.Level.RecordBarrier(" "),
		["BeginCapture"] = host => host.Level.BeginCapture(Capture(host) with { Description = " " }),
		["BeginCapture, author"] = host => host.Level.BeginCapture(Capture(host) with { Author = " " }),
		["TryBeginCapture"] = host => host.Level.TryBeginCapture(Capture(host) with { Description = " " }, out _, out _),
		["TryBeginCapture, author"] = host => host.Level.TryBeginCapture(Capture(host) with { Author = " " }, out _, out _),

		["UndoAsync of a step of another history"] = host => _ = host.Level.UndoAsync(host.Tree.UndoSteps[0]),
		["RedoAsync of a step of another history"] = host => _ = host.Level.RedoAsync(host.Tree.UndoSteps[0]),
		["UndoHereOnlyAsync of a step of another history"] = host => _ = host.Level.UndoHereOnlyAsync(host.Tree.UndoSteps[0]),
	};

	public static IEnumerable<object[]> Missing => s_missing.Keys.Select(call => new object[] { call });

	public static IEnumerable<object[]> Wrong => s_wrong.Keys.Select(call => new object[] { call });

	[TestMethod]
	[DynamicData(nameof(Missing))]
	public void ANullArgument_IsRefusedAtTheCall(string call) => Check<ArgumentNullException>(s_missing[call]);

	[TestMethod]
	[DynamicData(nameof(Wrong))]
	public void ABlankOrForeignArgument_IsRefusedAtTheCall(string call) => Check<ArgumentException>(s_wrong[call]);

	[TestMethod]
	public void AnEntryOfAFactoryThatNamesNoPlaces_ChangesEverything()
	{
		IUndoEntry[] entries =
		[
			UndoEntryFactory.Create("x", s_do, s_do),
			UndoEntryFactory.Create("x", s_doAsync, s_doAsync),
			UndoEntryFactory.CreateWithoutRedo("x", s_do),
			UndoEntryFactory.CreateWithoutRedo("x", s_doAsync),
		];

		foreach (IUndoEntry entry in entries)
			Assert.AreSame(UndoPlaces.Everything, entry.Places);
	}

	private static UndoCaptureRequest<string[]> Capture(UndoTestHost host) => host.CreateRequest("x", null, "r1/a");

	private static void Check<TException>(Action<UndoTestHost> call)
		where TException : ArgumentException
	{
		UndoTestHost host = new();

		_ = host.Write(null, "r1/a", "level");
		_ = host.Write(null, "r1/b", "tree", history: host.Tree);

		_ = Assert.ThrowsExactly<TException>(() => call(host));

		Assert.AreEqual("level", UndoTestHost.Show(host.Level.UndoSteps));
		Assert.AreEqual("tree", UndoTestHost.Show(host.Tree.UndoSteps));

		using UndoGroup? group = host.Level.TryBeginGroup("next", s_places, out UndoGroup? taken, out _) ? taken : null;
		Assert.IsNotNull(group, "The call took no place.");
	}
}
