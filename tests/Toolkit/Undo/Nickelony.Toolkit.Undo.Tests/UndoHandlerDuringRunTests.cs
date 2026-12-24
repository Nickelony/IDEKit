namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// Covers the handlers that hear of a change in the middle of a run: what they change themselves is a change of their own,
/// and not a part of the running entry.
/// </summary>
[TestClass]
public sealed class UndoHandlerDuringRunTests
{
	private readonly UndoTracker _tracker = new();
	private readonly UndoHistory _level;
	private readonly UndoHistory _notes;

	private int _value;

	public UndoHandlerDuringRunTests()
	{
		_level = _tracker.CreateHistory("level");
		_notes = _tracker.CreateHistory("notes");
	}

	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	/// <summary>
	/// Undoes an entry whose undo runs the undo of another history, so the handlers of that one run inside the entry.
	/// </summary>
	private async Task<UndoResult> UndoInsideAnEntryAsync(Action handle)
	{
		UndoHistory inner = _tracker.CreateHistory("inner");

		inner.Record(new RecordingUndoEntry("inner"));
		inner.StepChanged += (_, _) => handle();

		_level.Record(UndoEntryFactory.Create("outer", async token => _ = await inner.UndoAsync(token), _ => ValueTask.CompletedTask));
		return await _level.UndoAsync(Token);
	}

	private void Count()
	{
		_value++;
		_notes.Record(UndoEntryFactory.Create("count", () => _value--, () => _value++));
	}

	[TestMethod]
	public async Task ARecordOfAHandlerInsideAnEntry_IsAStepOfItsHistory()
	{
		UndoResult result = await UndoInsideAnEntryAsync(Count);

		Assert.AreEqual(UndoOutcome.Applied, result.Outcome);
		Assert.AreEqual(1, _value);
		Assert.IsTrue(_notes.IsDirty);

		Assert.AreEqual(UndoOutcome.Applied, (await _notes.UndoAsync(Token)).Outcome);
		Assert.AreEqual(0, _value);
	}

	[TestMethod]
	public async Task ARecordOfAHandlerBeforeAnEntryStarts_IsAStepOfItsHistory()
	{
		UndoPlaces a = UndoPlaces.Of("a");
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

		_level.StepChanged += (_, args) =>
		{
			if (args is { Kind: UndoStepChangeKind.Dropped, DropKind: UndoDropKind.Barrier })
				Count();
		};

		using (_tracker.BeginGroup("two", "ada"))
		{
			_level.Record(new RecordingUndoEntry("first") { Places = a });
			_level.Record(UndoEntryFactory.Create("second", async _ => await gate.Task, _ => ValueTask.CompletedTask, UndoPlaces.Of("b")));
		}

		Task<UndoResult> run = _level.ForAuthor("ada").UndoAsync(Token).AsTask();
		_level.Record(new RecordingUndoEntry("typed") { Author = "grace", Places = a });

		gate.SetResult();
		_ = await run;

		Assert.AreEqual("count", UndoTestHost.Show(_notes.UndoSteps));
	}

	[TestMethod]
	public async Task AGroupACaptureAndABarrierOfAHandler_CountAsThoseOfTheHandler()
	{
		_ = await UndoInsideAnEntryAsync(() =>
		{
			_notes.RecordBarrier("purge");

			using (_tracker.BeginGroup("group"))
				Count();

			using UndoCaptureHandle<int> capture = _notes.BeginCapture(new UndoCaptureRequest<int>
			{
				Description = "capture",
				CaptureState = () => _value,
				ApplyState = value => _value = value,
			});

			_value = 10;
			Assert.AreEqual(UndoCaptureOutcome.Recorded, capture.Commit());
		});

		Assert.AreEqual("capture | group", UndoTestHost.Show(_notes.UndoSteps));

		_ = await _notes.UndoAsync(Token);
		_ = await _notes.UndoAsync(Token);

		Assert.AreEqual(0, _value);
		Assert.AreEqual("Nothing to undo after purge.", (await _notes.UndoAsync(Token)).Message);
	}

	[TestMethod]
	public async Task ADisposalInsideAnEntry_RecordsAStepToo()
	{
		_notes.Record(new RecordingUndoEntry("older"));
		UndoHistory other = _tracker.CreateHistory("other");
		other.Record(new DisposableUndoEntry(Count));

		_level.Record(UndoEntryFactory.Create("outer", () => _tracker.RemoveHistory("other"), () => { }));
		_ = await _level.UndoAsync(Token);

		Assert.AreEqual("count | older", UndoTestHost.Show(_notes.UndoSteps));
	}

	[TestMethod]
	public async Task AnUndoOfAHandlerThatWouldWaitForTheRun_IsStillRefused_AndTheEntryKeepsWhatItChangesItself()
	{
		UndoResult? nested = null;
		IUndoEntry? seenByTheHandler = new RecordingUndoEntry("nobody");
		IUndoEntry? seenByTheEntry = null;

		_level.Record(new RecordingUndoEntry("older"));
		_notes.Record(new RecordingUndoEntry("note"));

		_notes.StepChanged += (_, args) =>
		{
			seenByTheHandler = _tracker.RunningEntry;
			nested = _level.UndoAsync(Token).AsTask().Result;
		};

		_level.Record(UndoEntryFactory.Create(
			"outer",

			() =>
			{
				_ = _notes.UndoAsync(Token);

				seenByTheEntry = _tracker.RunningEntry;
				_level.Record(new RecordingUndoEntry("made by the undo"));
			},

			() => { }
		));

		_ = await _level.UndoAsync(Token);

		Assert.AreEqual(UndoOutcome.Refused, nested?.Outcome);
		Assert.IsNull(seenByTheHandler, "The handler is no part of the entry.");
		Assert.AreEqual("outer", seenByTheEntry?.Description);
		Assert.AreEqual("older", UndoTestHost.Show(_level.UndoSteps));
	}

	private sealed class DisposableUndoEntry(Action dispose) : IUndoEntry, IDisposable
	{
		public string Description => "disposable";

		public ValueTask UndoAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

		public ValueTask RedoAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

		public void Dispose() => dispose();
	}
}
