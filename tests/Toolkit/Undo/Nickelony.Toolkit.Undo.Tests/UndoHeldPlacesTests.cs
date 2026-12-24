namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>What a change in progress holds, in which history, and what it leaves to everything beside it.</summary>
[TestClass]
public sealed class UndoHeldPlacesTests
{
	private readonly UndoTestHost _host = new();

	public TestContext TestContext { get; set; } = null!;

	private CancellationToken Token => TestContext.CancellationToken;

	private UndoHistory Level => _host.Level;

	private UndoHistory Tree => _host.Tree;

	[TestMethod]
	public async Task ARun_HoldsThePlacesOfItsEntry_InItsOwnHistoryAlone()
	{
		string? inLevel = null;
		string? inTree = null;

		_ = _host.Write(null, "r1/a", "move", onUndo: () => (inLevel, inTree) = (FindHolder(Level, "r1/a"), FindHolder(Tree, "r1/a")));
		_ = await Level.UndoAsync(Token);

		Assert.AreEqual("move", inLevel);
		Assert.IsNull(inTree);
	}

	[TestMethod]
	public async Task AGroup_HoldsInEachHistoryWhatItTookOrChangedThere()
	{
		_ = _host.Write("ada", "r1/a", "in level");
		_ = _host.Write("ada", "r1/b", "in tree", history: Tree);

		UndoGroup? group = null;
		_ = _host.InOwnFlow(() => Level.TryBeginGroup("group", UndoPlaces.Of("r1/b"), out group, out _, "bob"));

		Assert.IsNotNull(group);
		_ = _host.Write("bob", "r1/a", "changed", group, Tree);

		Assert.AreEqual(("r1/b", "r1/a"), (FindStep(Level, "r1/b")?.Places.ToString(), FindStep(Tree, "r1/a")?.Places.ToString()));
		Assert.AreEqual(UndoOutcome.Applied, (await Level.UndoAsync(Token)).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await Tree.UndoAsync(Token)).Outcome);

		group.Dispose();
	}

	[TestMethod]
	public void AGroupThatWasRefused_TakesNothingOfTheFlowThatAskedForIt()
	{
		using UndoCaptureHandle<string[]> capture = _host.InOwnFlow(() => _host.Capture("capture", "bob", "r1/a"));

		Assert.IsFalse(Level.TryBeginGroup("refused", UndoPlaces.Of("r1/a"), out _, out _, "ada"));

		_ = _host.Write("ada", "r2/a", "own");
		Assert.AreEqual("own", UndoTestHost.Show(Level.UndoSteps));
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public async Task ACaptureThatEndsInsideARun_FreesItsPlaces(bool isCommitted)
	{
		bool isBroken = false;

		_ = _host.Write(
			null,
			"r1/a",
			"move",
			onUndo: () =>
			{
				UndoCaptureRequest<string[]> request = _host.CreateRequest("capture", null, "r2/a");

				UndoCaptureHandle<string[]> capture = Level.BeginCapture(
					request with { CaptureState = () => isBroken ? throw new IOException("The disk is full.") : request.CaptureState() }
				);

				_host.Set("r2/a", "new");
				isBroken = !isCommitted;

				if (isCommitted)
					Assert.AreNotEqual(UndoCaptureOutcome.Recorded, capture.Commit());
				else
					_ = Assert.ThrowsExactly<IOException>(() => capture.Commit());
			}
		);

		Assert.AreEqual(UndoOutcome.Applied, (await Level.UndoAsync(Token)).Outcome);
		Assert.IsNull(FindHolder(Level, "r2/a"));
	}

	[TestMethod]
	public void ACaptureElsewhere_LeavesAnAmendAndTheOtherCaptureAsTheyWouldBeAlone()
	{
		IUndoEntry entry = _host.Write("ada", "r1/a", "move");

		using UndoCaptureHandle<string[]> elsewhere = _host.InOwnFlow(() => _host.Capture("elsewhere", "bob", "r2/a"));
		using UndoCaptureHandle<string[]> unchanged = _host.Capture("unchanged", "ada", "r1/b");

		Assert.IsTrue(Level.TryAmendNewest(entry, () => { }));
		Assert.AreEqual(UndoCaptureOutcome.Unchanged, unchanged.Commit());
		Assert.AreEqual("move", UndoTestHost.Show(Level.UndoSteps));
	}

	[TestMethod]
	public void ACaptureInAnotherHistory_LeavesASaveAsItIs()
	{
		_ = _host.Write(null, "r1/a", "move");
		using UndoCaptureHandle<string[]> capture = Tree.BeginCapture(_host.CreateRequest("capture", null, "r1/a"));

		Level.MarkSaved();
		Assert.IsFalse(Level.IsDirty);
	}

	[TestMethod]
	public async Task ARecordOfAnotherThreadAtThePlaceOfAnOpenCapture_JoinsIt()
	{
		UndoCaptureHandle<string[]> capture = _host.Capture("capture", "ada", "r1/a");

		WriteOnAnotherThread("r1/a", "inside");
		_host.Set("r1/a", "end");

		Assert.AreEqual(UndoCaptureOutcome.Recorded, capture.Commit());
		Assert.HasCount(1, Level.UndoSteps);

		Assert.AreEqual(UndoOutcome.Applied, (await Level.UndoAsync(Token)).Outcome);
		Assert.AreEqual("- - -", _host.Values);
	}

	[TestMethod]
	public void ARecordElsewhereWhileACaptureReadsItsFirstState_IsAStepOfItsOwn()
	{
		UndoCaptureRequest<string[]> request = _host.CreateRequest("capture", "ada", "r1/a");
		bool isFirst = true;

		string[] Read()
		{
			if (isFirst)
			{
				isFirst = false;
				WriteOnAnotherThread("r2/a", "beside");
			}

			return request.CaptureState();
		}

		UndoCaptureHandle<string[]> capture = Level.BeginCapture(request with { CaptureState = Read });
		_host.Set("r1/a", "new");

		Assert.AreEqual(UndoCaptureOutcome.Recorded, capture.Commit());
		Assert.AreEqual("capture | beside", UndoTestHost.Show(Level.UndoSteps));
	}

	// The step changed the place of the capture too, but in the other history.
	[TestMethod]
	public void AStepOfTwoHistoriesThatLeaves_EndsOnlyACaptureAtAPlaceThatItChangedInThatHistory()
	{
		UndoCaptureHandle<string[]> capture = _host.Capture("capture", "ada", "r1/b");
		UndoGroup group = _host.Open("group", "bob");

		_ = _host.Write("bob", "r1/a", "in level", group);
		_ = _host.Write("bob", "r1/b", "in tree", group, Tree);
		group.Dispose();

		Tree.RecordBarrier("import");
		_host.Set("r1/b", "new");

		Assert.AreEqual(UndoCaptureOutcome.Recorded, capture.Commit());
	}

	private void WriteOnAnotherThread(string place, string value)
	{
		Thread thread = new(() => _host.Write("bob", place, value));

		thread.UnsafeStart();
		thread.Join();
	}

	private string? FindHolder(UndoHistory history, string place) => FindStep(history, place)?.Description;

	/// <summary>Finds what holds a place of a history, as another author sees it.</summary>
	private UndoStep? FindStep(UndoHistory history, string place) => _host.InOwnFlow(() =>
	{
		if (!history.TryBeginGroup("probe", UndoPlaces.Of(place), out UndoGroup? probe, out UndoStep? holder, "probe"))
			return holder;

		probe.Dispose();
		return null;
	});
}
