namespace Nickelony.Toolkit.AsyncCoordination.Tests;

/// <summary>
/// Pins the single-shot contract of the unsubscribe handle: the action runs on the first dispose, from any thread,
/// and never again.
/// </summary>
[TestClass]
public sealed class ActionSubscriptionTests
{
	[TestMethod]
	public void Constructor_NullAction_ThrowsArgumentNullException() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new ActionSubscription(null!));

	[TestMethod]
	public void Dispose_RunsTheUnsubscribeActionOnce()
	{
		int calls = 0;
		var subscription = new ActionSubscription(() => calls++);

		Assert.AreEqual(0, calls);

		subscription.Dispose();

		Assert.AreEqual(1, calls);
	}

	[TestMethod]
	public void Dispose_Repeatedly_RunsTheActionOnlyOnce()
	{
		int calls = 0;

		var subscription = new ActionSubscription(() => calls++);

		subscription.Dispose();
		subscription.Dispose();
		subscription.Dispose();

		Assert.AreEqual(1, calls);
	}

	[TestMethod]
	public void Dispose_Concurrently_RunsTheActionOnlyOnce()
	{
		for (int round = 0; round < 200; round++)
		{
			int calls = 0;
			var subscription = new ActionSubscription(() => Interlocked.Increment(ref calls));

			Parallel.For(0, 8, _ => subscription.Dispose());

			Assert.AreEqual(1, calls);
		}
	}

	[TestMethod]
	public void Dispose_AnActionThatThrows_PropagatesOnceAndRunsNoMore()
	{
		int calls = 0;

		var subscription = new ActionSubscription(() =>
		{
			calls++;
			throw new InvalidOperationException("unsubscribe failed");
		});

		Assert.ThrowsExactly<InvalidOperationException>(subscription.Dispose);
		subscription.Dispose();

		Assert.AreEqual(1, calls);
	}

	[TestMethod]
	public void Using_DetachesWhenTheScopeEnds()
	{
		bool attached = true;

		using (new ActionSubscription(() => attached = false))
			Assert.IsTrue(attached);

		Assert.IsFalse(attached);
	}
}
