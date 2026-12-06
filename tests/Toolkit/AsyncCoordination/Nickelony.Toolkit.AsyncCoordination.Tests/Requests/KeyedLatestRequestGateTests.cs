namespace Nickelony.Toolkit.AsyncCoordination.Tests;

/// <summary>Covers the keyed gate's supersession, comparer, lease and close rules directly.</summary>
[TestClass]
public sealed class KeyedLatestRequestGateTests
{
	[TestMethod]
	public void Begin_PublishesAFreshLinkedToken()
	{
		var gate = new KeyedLatestRequestGate<string>(StringComparer.Ordinal);
		using var callerSource = new CancellationTokenSource();

		using KeyedRequestLease<string> lease = gate.Begin("a", callerSource.Token);

		Assert.IsFalse(lease.CancellationToken.IsCancellationRequested);

		callerSource.Cancel();

		Assert.IsTrue(lease.CancellationToken.IsCancellationRequested);
	}

	[TestMethod]
	public void Begin_ForTheSameKey_CancelsThePreviousRequest()
	{
		var gate = new KeyedLatestRequestGate<string>(StringComparer.Ordinal);

		using KeyedRequestLease<string> first = gate.Begin("a", CancellationToken.None);
		using KeyedRequestLease<string> second = gate.Begin("a", CancellationToken.None);

		Assert.IsTrue(first.CancellationToken.IsCancellationRequested);
		Assert.IsFalse(second.CancellationToken.IsCancellationRequested);
	}

	[TestMethod]
	public void Begin_ForAnotherKey_LeavesTheOtherRequestRunning()
	{
		var gate = new KeyedLatestRequestGate<string>(StringComparer.Ordinal);

		using KeyedRequestLease<string> first = gate.Begin("a", CancellationToken.None);
		using KeyedRequestLease<string> second = gate.Begin("b", CancellationToken.None);

		Assert.IsFalse(first.CancellationToken.IsCancellationRequested);
		Assert.IsFalse(second.CancellationToken.IsCancellationRequested);
	}

	[TestMethod]
	public void Begin_UnderACaseInsensitiveComparer_CancelsTheRequestOfAKeyThatDiffersOnlyByCase()
	{
		var gate = new KeyedLatestRequestGate<string>(StringComparer.OrdinalIgnoreCase);

		using KeyedRequestLease<string> first = gate.Begin("Case", CancellationToken.None);
		using KeyedRequestLease<string> second = gate.Begin("CASE", CancellationToken.None);

		Assert.IsTrue(first.CancellationToken.IsCancellationRequested);
		Assert.IsFalse(second.CancellationToken.IsCancellationRequested);
	}

	[TestMethod]
	public void Begin_UnderACaseSensitiveComparer_LeavesTheRequestOfAKeyThatDiffersOnlyByCaseRunning()
	{
		var gate = new KeyedLatestRequestGate<string>(StringComparer.Ordinal);

		using KeyedRequestLease<string> first = gate.Begin("Case", CancellationToken.None);
		using KeyedRequestLease<string> second = gate.Begin("CASE", CancellationToken.None);

		Assert.IsFalse(first.CancellationToken.IsCancellationRequested);
		Assert.IsFalse(second.CancellationToken.IsCancellationRequested);
	}

	[TestMethod]
	public void Dispose_OfASupersededLease_KeepsTheReplacementPublished()
	{
		var gate = new KeyedLatestRequestGate<string>(StringComparer.Ordinal);

		KeyedRequestLease<string> first = gate.Begin("a", CancellationToken.None);
		using KeyedRequestLease<string> second = gate.Begin("a", CancellationToken.None);

		first.Dispose();
		gate.Cancel("a");

		Assert.IsTrue(second.CancellationToken.IsCancellationRequested);
	}

	[TestMethod]
	public void Dispose_OfTheCurrentLease_ReleasesTheSlotSoCancelHasNothingToCancel()
	{
		var gate = new KeyedLatestRequestGate<string>(StringComparer.Ordinal);

		KeyedRequestLease<string> lease = gate.Begin("a", CancellationToken.None);

		lease.Dispose();
		gate.Cancel("a");

		Assert.IsFalse(lease.CancellationToken.IsCancellationRequested, "A settled request is not canceled afterwards.");
	}

	[TestMethod]
	public void Cancel_CancelsTheRequestForOneKey()
	{
		var gate = new KeyedLatestRequestGate<string>(StringComparer.Ordinal);

		using KeyedRequestLease<string> lease = gate.Begin("a", CancellationToken.None);

		gate.Cancel("a");

		Assert.IsTrue(lease.CancellationToken.IsCancellationRequested);
	}

	[TestMethod]
	public void Close_CancelsEveryRequestAndClosesTheGate()
	{
		var gate = new KeyedLatestRequestGate<string>(StringComparer.Ordinal);

		using KeyedRequestLease<string> first = gate.Begin("a", CancellationToken.None);
		using KeyedRequestLease<string> second = gate.Begin("b", CancellationToken.None);

		gate.Close();

		Assert.IsTrue(first.CancellationToken.IsCancellationRequested);
		Assert.IsTrue(second.CancellationToken.IsCancellationRequested);
	}

	[TestMethod]
	public void Begin_AfterClose_ReturnsACanceledLeaseThatHoldsNoSlot()
	{
		var gate = new KeyedLatestRequestGate<string>(StringComparer.Ordinal);

		gate.Close();

		using KeyedRequestLease<string> lease = gate.Begin("a", CancellationToken.None);

		Assert.IsTrue(lease.CancellationToken.IsCancellationRequested);
	}

	[TestMethod]
	public void Close_CalledTwice_StaysClosedAndDoesNotThrow()
	{
		var gate = new KeyedLatestRequestGate<string>(StringComparer.Ordinal);

		gate.Close();
		gate.Close();

		using KeyedRequestLease<string> lease = gate.Begin("a", CancellationToken.None);

		Assert.IsTrue(lease.CancellationToken.IsCancellationRequested);
	}

	[TestMethod]
	public void Close_FromInsideARequest_Completes()
	{
		var gate = new KeyedLatestRequestGate<string>(StringComparer.Ordinal);

		using KeyedRequestLease<string> lease = gate.Begin("a", CancellationToken.None);

		// The close never waits for a request in flight, so a request that closes its own gate cannot deadlock.
		Task.Run(gate.Close).GetAwaiter().GetResult();

		Assert.IsTrue(lease.CancellationToken.IsCancellationRequested);
	}

	[TestMethod]
	public void Dispose_OfTheDefaultLease_DoesNothing()
	{
		KeyedRequestLease<string> lease = default;

		lease.Dispose();

		Assert.IsFalse(lease.CancellationToken.IsCancellationRequested);
	}

	[TestMethod]
	public void Begin_CancelAndClose_ContainACancellationCallbackThatThrows()
	{
		var gate = new KeyedLatestRequestGate<string>(StringComparer.Ordinal);

		KeyedRequestLease<string> first = gate.Begin("a", CancellationToken.None);
		first.CancellationToken.Register(static () => throw new InvalidOperationException("callback fault"));

		using KeyedRequestLease<string> second = gate.Begin("a", CancellationToken.None);

		second.CancellationToken.Register(static () => throw new InvalidOperationException("callback fault"));
		gate.Cancel("a");

		using KeyedRequestLease<string> third = gate.Begin("b", CancellationToken.None);

		third.CancellationToken.Register(static () => throw new InvalidOperationException("callback fault"));
		gate.Close();

		Assert.IsTrue(first.CancellationToken.IsCancellationRequested);
		Assert.IsTrue(second.CancellationToken.IsCancellationRequested);
		Assert.IsTrue(third.CancellationToken.IsCancellationRequested);
	}

	[TestMethod]
	public void Constructor_WithoutAComparer_UsesTheDefaultComparerOfTheKey()
	{
		var gate = new KeyedLatestRequestGate<string>();

		using KeyedRequestLease<string> first = gate.Begin("a", CancellationToken.None);
		using KeyedRequestLease<string> other = gate.Begin("A", CancellationToken.None);
		using KeyedRequestLease<string> same = gate.Begin("a", CancellationToken.None);

		Assert.IsFalse(other.CancellationToken.IsCancellationRequested, "The default comparer of a string is case sensitive.");
		Assert.IsTrue(first.CancellationToken.IsCancellationRequested);
		Assert.IsFalse(same.CancellationToken.IsCancellationRequested);
	}

	[TestMethod]
	public void Constructor_GivenANullComparer_UsesTheDefaultComparerOfTheKey()
	{
		var gate = new KeyedLatestRequestGate<string>(comparer: null);

		using KeyedRequestLease<string> first = gate.Begin("a", CancellationToken.None);
		using KeyedRequestLease<string> second = gate.Begin("a", CancellationToken.None);

		Assert.IsTrue(first.CancellationToken.IsCancellationRequested);
		Assert.IsFalse(second.CancellationToken.IsCancellationRequested);
	}

	[TestMethod]
	public void Begin_ANullKey_ThrowsBeforeItLinksASourceAndAlsoAfterTheGateClosed()
	{
		var gate = new KeyedLatestRequestGate<string>(StringComparer.Ordinal);
		using var callerSource = new CancellationTokenSource();

		Assert.ThrowsExactly<ArgumentNullException>(() => gate.Begin(null!, callerSource.Token));

		gate.Close();

		Assert.ThrowsExactly<ArgumentNullException>(() => gate.Begin(null!, CancellationToken.None));
	}

	[TestMethod]
	public void Cancel_ANullKey_Throws()
	{
		var gate = new KeyedLatestRequestGate<string>(StringComparer.Ordinal);

		Assert.ThrowsExactly<ArgumentNullException>(() => gate.Cancel(null!));
	}

	[TestMethod]
	public void Begin_ACancellationCallbackOfTheSupersededRequestThatThrows_GoesToTheReportFault()
	{
		List<Exception> faults = [];
		var gate = new KeyedLatestRequestGate<string>(StringComparer.Ordinal, reportFault: faults.Add);
		InvalidOperationException failure = new("callback fault");

		using KeyedRequestLease<string> first = gate.Begin("a", CancellationToken.None);

		first.CancellationToken.Register(() => throw failure);

		using KeyedRequestLease<string> second = gate.Begin("a", CancellationToken.None);

		AggregateException aggregate = Assert.IsInstanceOfType<AggregateException>(Assert.ContainsSingle(faults));

		Assert.AreSame(failure, Assert.ContainsSingle(aggregate.InnerExceptions));
		Assert.IsFalse(second.CancellationToken.IsCancellationRequested);
	}

	[TestMethod]
	public void CancelAndClose_ACancellationCallbackThatThrowsAndNoReportFault_DropsTheFault()
	{
		var gate = new KeyedLatestRequestGate<string>();

		using KeyedRequestLease<string> lease = gate.Begin("a", CancellationToken.None);

		lease.CancellationToken.Register(static () => throw new InvalidOperationException("callback fault"));

		gate.Cancel("a");
		gate.Close();

		Assert.IsTrue(lease.CancellationToken.IsCancellationRequested);
	}
}
