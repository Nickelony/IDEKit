using Nickelony.Toolkit.AsyncCoordination.Threading;

namespace Nickelony.Toolkit.QuickPick.Tests;

public sealed partial class QuickPickControllerTests
{
	[TestMethod]
	public void Constructor_WithADispatcher_NeedsNoSynchronizationContextOnTheCreatingThread()
	{
		using var thread = new FakePumpedUiThread(installSynchronizationContext: false);
		using var dispatcher = new DedicatedThreadDispatcher("quick pick test");

		Assert.IsNull(SynchronizationContext.Current);

		QuickPickController controller = new(Modes(ProviderOf("")), dispatcher: dispatcher);

		controller.Dispose();
	}

	[TestMethod]
	public void ADispatcher_IsTheOwnerThread_ThatRunsTheProviderAndGuardsTheMembers()
	{
		ScriptedQuickPickProvider provider = ProviderOf("", "alpha", "beta");

		using var thread = new FakePumpedUiThread(installSynchronizationContext: false);
		using var dispatcher = new DedicatedThreadDispatcher("quick pick test");

		int ownerThreadId = dispatcher.Invoke(() => Environment.CurrentManagedThreadId);
		QuickPickController controller = new(Modes(provider), dispatcher: dispatcher);

		Assert.ThrowsExactly<InvalidOperationException>(() => controller.Open(), "The creating thread is not the owner when a dispatcher is passed.");

		dispatcher.Invoke(() => controller.Open());

		Assert.AreSequenceEqual([ownerThreadId], provider.RequestThreadIds);
		Assert.HasCount(2, dispatcher.Invoke(() => controller.State.Rows));

		controller.Dispose();
		dispatcher.Invoke(() => { });
	}

	[TestMethod]
	public void ADispatcher_RunsTheDebounce_AndTheTimeProviderIsIgnored()
	{
		ScriptedQuickPickProvider provider = ProviderOf("", "alpha", "beta");

		var dispatcherClock = new FakeTimeProvider();
		var ignoredClock = new FakeTimeProvider();

		using var thread = new FakePumpedUiThread(installSynchronizationContext: false);
		using var dispatcher = new DedicatedThreadDispatcher("quick pick test", dispatcherClock);

		QuickPickController controller = new(Modes(provider), dispatcher: dispatcher, timeProvider: ignoredClock);

		dispatcher.Invoke(() => controller.Open());
		dispatcher.Invoke(() => controller.SetText("al"));

		Assert.AreEqual(0, ignoredClock.ArmedTimerCount, "The time provider feeds only the dispatcher that the controller creates itself.");
		Assert.IsGreaterThan(0, dispatcherClock.ArmedTimerCount, "The debounce runs through the Schedule of the dispatcher.");
		Assert.HasCount(1, provider.Requests, "The query of the typed text waits for the debounce.");

		dispatcherClock.Advance(QuickPickControllerOptions.Default.QueryDebounceDelay);
		dispatcher.Invoke(() => { });

		Assert.AreSequenceEqual(["", "al"], provider.Requests.Select(static request => request.Query));

		controller.Dispose();
		dispatcher.Invoke(() => { });
	}
}
