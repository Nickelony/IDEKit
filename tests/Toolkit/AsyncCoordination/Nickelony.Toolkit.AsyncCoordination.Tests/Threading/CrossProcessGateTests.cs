namespace Nickelony.Toolkit.AsyncCoordination.Tests;

/// <summary>Covers the named mutex turn: one holder at a time, a cancelable wait, and a name that is the same for every spelling of a path.</summary>
[TestClass]
public sealed class CrossProcessGateTests
{
	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	private static string UniqueName() => "Nickelony.Tests.CrossProcessGate." + Guid.NewGuid().ToString("N");

	[TestMethod]
	public async Task Enter_WhileAnotherThreadHoldsTheTurn_WaitsUntilItIsReleased()
	{
		var gate = new CrossProcessGate(UniqueName());
		var held = new ManualResetEventSlim();
		var release = new ManualResetEventSlim();

		Task holder = Task.Factory.StartNew(
			() =>
			{
				using IDisposable turn = gate.Enter(Token);

				held.Set();
				release.Wait(Token);
			},
			Token,
			TaskCreationOptions.LongRunning,
			TaskScheduler.Default
		);

		held.Wait(Token);

		Task<bool> contender = Task.Factory.StartNew(
			() =>
			{
				using IDisposable turn = gate.Enter(Token);

				return true;
			},
			Token,
			TaskCreationOptions.LongRunning,
			TaskScheduler.Default
		);

		await Task.Delay(50, Token);
		Assert.IsFalse(contender.IsCompleted, "The contender waits while the holder has the turn.");

		release.Set();
		await holder;

		Assert.IsTrue(await contender);
	}

	[TestMethod]
	public async Task Enter_WhenCanceledWhileWaiting_Throws()
	{
		var gate = new CrossProcessGate(UniqueName());
		var held = new ManualResetEventSlim();
		var release = new ManualResetEventSlim();

		Task holder = Task.Factory.StartNew(
			() =>
			{
				using IDisposable turn = gate.Enter(Token);

				held.Set();
				release.Wait(Token);
			},
			Token,
			TaskCreationOptions.LongRunning,
			TaskScheduler.Default
		);

		held.Wait(Token);
		using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

		await Assert.ThrowsAsync<OperationCanceledException>(() => Task.Run(() => gate.Enter(cancellation.Token), Token));

		release.Set();
		await holder;
	}

	[TestMethod]
	public void Enter_WhenTheNameBelongsToAnObjectOfAnotherKind_ThrowsWaitHandleCannotBeOpened()
	{
		if (!OperatingSystem.IsWindows())
			Assert.Inconclusive("Only Windows shares one namespace between mutexes and other named objects.");

		string name = UniqueName();

		using var other = new EventWaitHandle(initialState: false, EventResetMode.ManualReset, name);

		Assert.ThrowsExactly<WaitHandleCannotBeOpenedException>(() => new CrossProcessGate(name).Enter(Token));
	}

	[TestMethod]
	public void Enter_OfACanceledToken_ThrowsBeforeItWaits()
	{
		using var canceled = new CancellationTokenSource();
		canceled.Cancel();

		Assert.ThrowsExactly<OperationCanceledException>(() => new CrossProcessGate(UniqueName()).Enter(canceled.Token));
	}

	[TestMethod]
	public void Enter_AfterTheTurnWasReleased_TakesItAgain()
	{
		var gate = new CrossProcessGate(UniqueName());

		gate.Enter(Token).Dispose();
		using IDisposable again = gate.Enter(Token);
	}

	[TestMethod]
	public void Dispose_OfATurn_Twice_DoesNotThrow()
	{
		IDisposable turn = new CrossProcessGate(UniqueName()).Enter(Token);

		turn.Dispose();
		turn.Dispose();
	}

	[TestMethod]
	public void Dispose_OnAnotherThread_ThrowsAndKeepsTheTurnForTheOwner()
	{
		var gate = new CrossProcessGate(UniqueName());
		IDisposable turn = gate.Enter(Token);
		Exception? foreign = null;

		// The test stays on one thread without an await, because the owner thread has to dispose the turn.
		var other = new Thread(() =>
		{
			try
			{
				turn.Dispose();
			}
			catch (Exception exception)
			{
				foreign = exception;
			}
		});

		other.Start();
		other.Join();

		Assert.IsInstanceOfType<InvalidOperationException>(foreign);

		turn.Dispose();

		bool entered = false;
		var contender = new Thread(() =>
		{
			using IDisposable again = gate.Enter(Token);

			entered = true;
		});

		contender.Start();
		contender.Join();

		Assert.IsTrue(entered, "The dispose on the owner thread released the turn.");
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public async Task Enter_AfterTheHolderEndedWithoutReleasing_TakesTheAbandonedTurn()
	{
		var gate = new CrossProcessGate(UniqueName());

		var holder = new Thread(() => _ = gate.Enter(Token));

		holder.Start();
		holder.Join();

		bool entered = await Task.Run(
			() =>
			{
				using IDisposable turn = gate.Enter(Token);

				return true;
			},
			Token
		);

		Assert.IsTrue(entered);
	}

	[TestMethod]
	public void NameForPath_IsTheSameForEverySpellingOfThePath()
	{
		string root = Path.GetTempPath();
		string a = CrossProcessGate.NameForPath("Tests.Build", Path.Combine(root, "Tool"));
		string b = CrossProcessGate.NameForPath("Tests.Build", Path.Combine(root, "Tool") + Path.DirectorySeparatorChar);
		string c = CrossProcessGate.NameForPath("Tests.Build", Path.Combine(root, "TOOL"));

		Assert.AreEqual(a, b);
		Assert.AreEqual(a, c);
		StringAssert.StartsWith(a, @"Local\Tests.Build.");
	}

	[TestMethod]
	public void NameForPath_DiffersByPathAndByPrefix()
	{
		string root = Path.GetTempPath();

		Assert.AreNotEqual(CrossProcessGate.NameForPath("A", Path.Combine(root, "x")), CrossProcessGate.NameForPath("A", Path.Combine(root, "y")));
		Assert.AreNotEqual(CrossProcessGate.NameForPath("A", Path.Combine(root, "x")), CrossProcessGate.NameForPath("B", Path.Combine(root, "x")));
	}

	[TestMethod]
	public void Constructor_OfABlankName_Throws() => Assert.ThrowsExactly<ArgumentException>(() => new CrossProcessGate(" "));
}
