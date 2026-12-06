namespace Nickelony.Toolkit.AsyncCoordination.Tests;

/// <summary>Covers the per-key turns: one caller at a time on a key, in order, with other keys unaffected and no entry kept for an idle key.</summary>
[TestClass]
public sealed class KeyedTurnGateTests
{
	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	[TestMethod]
	public async Task EnterAsync_OnTheSameKey_LetsOneCallerAtATimeInTheOrderOfArrival()
	{
		var gate = new KeyedTurnGate<string>();
		var order = new List<int>();

		IDisposable first = await gate.EnterAsync("a", Token);
		Task second = RunAsync(gate, "a", 2, order);
		Task third = RunAsync(gate, "a", 3, order);

		await Task.Delay(30, Token);
		Assert.IsEmpty(order, "Nobody enters while the first holds the turn.");

		first.Dispose();
		await Task.WhenAll(second, third);

		Assert.AreSequenceEqual([2, 3], order);
	}

	private async Task RunAsync(KeyedTurnGate<string> gate, string key, int id, List<int> order)
	{
		using IDisposable turn = await gate.EnterAsync(key, Token);

		order.Add(id);
	}

	[TestMethod]
	public async Task EnterAsync_OnAnotherKey_DoesNotWait()
	{
		var gate = new KeyedTurnGate<string>();

		using IDisposable first = await gate.EnterAsync("a", Token);
		using IDisposable second = await gate.EnterAsync("b", Token).WaitAsync(TimeSpan.FromSeconds(5), Token);

		Assert.AreEqual(2, gate.ActiveKeyCount);
	}

	[TestMethod]
	public async Task EnterAsync_WithAComparer_TreatsKeysThatDifferInCaseAsOne()
	{
		var gate = new KeyedTurnGate<string>(StringComparer.OrdinalIgnoreCase);

		using IDisposable first = await gate.EnterAsync(@"C:\Projects\A.trproj", Token);
		Task<IDisposable> second = gate.EnterAsync(@"c:\projects\a.TRPROJ", Token);

		await Task.Delay(30, Token);

		Assert.IsFalse(second.IsCompleted);
	}

	[TestMethod]
	public async Task EnterAsync_WhenCanceledWhileWaiting_ThrowsAndNeverHoldsTheTurn()
	{
		var gate = new KeyedTurnGate<string>();
		using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);

		IDisposable first = await gate.EnterAsync("a", Token);
		Task<IDisposable> waiting = gate.EnterAsync("a", cancellation.Token);

		await cancellation.CancelAsync();
		await Assert.ThrowsAsync<OperationCanceledException>(() => waiting);

		first.Dispose();

		using IDisposable next = await gate.EnterAsync("a", Token).WaitAsync(TimeSpan.FromSeconds(5), Token);

		Assert.AreEqual(1, gate.ActiveKeyCount);
	}

	[TestMethod]
	public async Task Dispose_OfATurn_Twice_ReleasesItOnce()
	{
		var gate = new KeyedTurnGate<string>();
		IDisposable first = await gate.EnterAsync("a", Token);
		Task<IDisposable> second = gate.EnterAsync("a", Token);

		first.Dispose();
		first.Dispose();

		using IDisposable turn = await second.WaitAsync(TimeSpan.FromSeconds(5), Token);
		Task<IDisposable> third = gate.EnterAsync("a", Token);

		await Task.Delay(30, Token);

		Assert.IsFalse(third.IsCompleted, "A second dispose of the first turn must not release the turn of the second caller.");
	}

	[TestMethod]
	public async Task ActiveKeyCount_AfterEveryTurnIsReleased_IsZero()
	{
		var gate = new KeyedTurnGate<int>();

		for (int key = 0; key < 100; key++)
		{
			using IDisposable turn = await gate.EnterAsync(key, Token);
		}

		Assert.AreEqual(0, gate.ActiveKeyCount);
	}

	[TestMethod]
	public async Task EnterAsync_UnderContention_NeverOverlapsOnOneKey()
	{
		var gate = new KeyedTurnGate<string>();
		int inside = 0;
		int overlaps = 0;

		await Task.WhenAll(
			Enumerable
				.Range(0, 50)
				.Select(_ =>
					Task.Run(
						async () =>
						{
							for (int i = 0; i < 20; i++)
							{
								using IDisposable turn = await gate.EnterAsync("k", Token);

								if (Interlocked.Increment(ref inside) != 1)
									Interlocked.Increment(ref overlaps);

								await Task.Yield();
								Interlocked.Decrement(ref inside);
							}
						},
						Token
					)
				)
		);

		Assert.AreEqual(0, overlaps);
		Assert.AreEqual(0, gate.ActiveKeyCount);
	}

	[TestMethod]
	public async Task EnterAsync_OfANullKey_Throws() =>
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => new KeyedTurnGate<string>().EnterAsync(null!, Token));

	[TestMethod]
	public async Task EnterAsync_AfterANullKeyWasRefused_StillAdmitsAnotherKeyAndLeavesNoEntry()
	{
		var gate = new KeyedTurnGate<string>();

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => gate.EnterAsync(null!, Token));

		using (await gate.EnterAsync("a", Token))
			Assert.AreEqual(1, gate.ActiveKeyCount);

		Assert.AreEqual(0, gate.ActiveKeyCount);
	}

	[TestMethod]
	public async Task Constructor_WithoutAComparerAndGivenANullComparer_BothUseTheDefaultComparerOfTheKey()
	{
		foreach (KeyedTurnGate<string> gate in new[] { new KeyedTurnGate<string>(), new KeyedTurnGate<string>(comparer: null) })
		{
			using IDisposable turn = await gate.EnterAsync("a", Token);
			using IDisposable other = await gate.EnterAsync("A", Token).WaitAsync(TimeSpan.FromSeconds(10), Token);

			Assert.AreEqual(2, gate.ActiveKeyCount, "The default comparer of a string is case sensitive, so the two keys do not share a turn.");
		}
	}
}
