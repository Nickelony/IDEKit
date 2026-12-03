namespace Nickelony.Toolkit.QuickPick.Tests;

public sealed partial class QuickPickControllerTests
{
	/// <summary>
	/// Holds the answer of every query until the test releases it, and keeps each request so the test reports interim
	/// items through it.
	/// </summary>
	private sealed class InterimQueries
	{
		private readonly List<(QuickPickRequest Request, TaskCompletionSource<IReadOnlyList<QuickPickItem>> Gate)> _queries = [];

		public InterimQueries(ScriptedQuickPickProvider provider)
		{
			provider.Answer = (request, _) =>
			{
				var gate = new TaskCompletionSource<IReadOnlyList<QuickPickItem>>(TaskCreationOptions.RunContinuationsAsynchronously);

				lock (_queries)
					_queries.Add((request, gate));

				return gate.Task;
			};
		}

		public int Count
		{
			get
			{
				lock (_queries)
					return _queries.Count;
			}
		}

		/// <summary>Reports the items through the request of the query, which is the newest by default.</summary>
		public void Report(string[] keys, int query = -1)
		{
			QuickPickRequest request;

			lock (_queries)
				request = _queries[query < 0 ? _queries.Count - 1 : query].Request;

			request.ReportInterimItems!([.. keys.Select(key => ScriptedQuickPickProvider.Item(key))]);
		}

		public void Release(string[] keys, int query = -1)
		{
			TaskCompletionSource<IReadOnlyList<QuickPickItem>> gate;

			lock (_queries)
				gate = _queries[query < 0 ? _queries.Count - 1 : query].Gate;

			gate.SetResult([.. keys.Select(key => ScriptedQuickPickProvider.Item(key))]);
		}
	}

	[TestMethod]
	public void ReportInterimItems_ListsTheItemsBeforeTheAnswerAndTheAnswerReplacesThem()
	{
		var provider = new ScriptedQuickPickProvider();
		var queries = new InterimQueries(provider);

		using var host = new QuickPickTestHost(provider);

		host.Controller.Open();
		queries.Report(["a", "b"]);
		host.Dispatcher.PumpUntil(() => host.Keys.Count == 2);

		Assert.AreSequenceEqual(["a", "b"], [.. host.Keys]);
		Assert.IsTrue(host.Controller.State.IsOpen);

		queries.Report(["a", "b", "c"]);
		host.Dispatcher.PumpUntil(() => host.Keys.Count == 3);

		queries.Release(["a", "b", "c", "d"]);
		host.Dispatcher.PumpUntil(() => host.Keys.Count == 4);

		Assert.AreSequenceEqual(["a", "b", "c", "d"], [.. host.Keys]);
	}

	[TestMethod]
	public void ReportInterimItems_RanksTheItemsLikeTheAnswer()
	{
		var provider = new ScriptedQuickPickProvider();
		var queries = new InterimQueries(provider);

		using var host = new QuickPickTestHost(provider);

		host.Controller.Open("be");
		queries.Report(["alpha", "beta", "gamma"]);
		host.Dispatcher.PumpUntil(() => host.Keys.Count > 0);

		Assert.AreSequenceEqual(["beta"], [.. host.Keys]);
	}

	[TestMethod]
	public void ReportInterimItems_KeepsTheQueryPendingSoTheBusyStateStays()
	{
		var provider = new ScriptedQuickPickProvider();
		var queries = new InterimQueries(provider);

		using var host = new QuickPickTestHost(provider);

		host.Controller.Open();
		queries.Report(["a"]);
		host.Dispatcher.PumpUntil(() => host.Keys.Count == 1);
		host.Dispatcher.Advance(QuickPickControllerOptions.Default.BusyDelay);

		Assert.IsTrue(host.Controller.State.IsBusy);

		queries.Release(["a", "b"]);
		host.Dispatcher.PumpUntil(() => host.Keys.Count == 2);

		Assert.IsFalse(host.Controller.State.IsBusy);
	}

	[TestMethod]
	public void ReportInterimItems_AnEmptyList_ChangesNothing()
	{
		var provider = new ScriptedQuickPickProvider();
		var queries = new InterimQueries(provider);

		using var host = new QuickPickTestHost(provider);

		host.Controller.Open();

		int published = host.States.Count;

		queries.Report([]);
		host.Dispatcher.PumpUntilIdle();

		Assert.AreEqual(published, host.States.Count);
	}

	[TestMethod]
	public void ReportInterimItems_AfterTheAnswerApplied_IsIgnored()
	{
		var provider = new ScriptedQuickPickProvider();
		var queries = new InterimQueries(provider);

		using var host = new QuickPickTestHost(provider);

		host.Controller.Open();
		queries.Release(["a"]);
		host.Dispatcher.PumpUntil(() => host.Keys.Count == 1);

		queries.Report(["late", "later"]);
		host.Dispatcher.PumpUntilIdle();

		Assert.AreSequenceEqual(["a"], [.. host.Keys]);
	}

	[TestMethod]
	public void ReportInterimItems_OfAQueryThatANewerTextSuperseded_IsIgnored()
	{
		var provider = new ScriptedQuickPickProvider();
		var queries = new InterimQueries(provider);

		using var host = new QuickPickTestHost(provider);

		host.Controller.Open();
		host.Controller.SetText("x");
		host.PassDebounce();

		Assert.AreEqual(2, queries.Count);

		queries.Report(["stale", "older"], query: 0);
		host.Dispatcher.PumpUntilIdle();

		Assert.IsEmpty(host.Keys);

		queries.Report(["x1"], query: 1);
		host.Dispatcher.PumpUntil(() => host.Keys.Count == 1);

		Assert.AreSequenceEqual(["x1"], [.. host.Keys]);
	}

	[TestMethod]
	public void ReportInterimItems_ReportsThatArriveBeforeTheDispatcherRuns_ListOnlyTheNewestOne()
	{
		var provider = new ScriptedQuickPickProvider();
		var queries = new InterimQueries(provider);

		using var host = new QuickPickTestHost(provider);

		host.Controller.Open();

		int published = host.States.Count;

		for (int count = 1; count <= 50; count++)
			queries.Report([.. Enumerable.Range(0, count).Select(index => $"k{index}")]);

		host.Dispatcher.PumpUntilIdle();

		Assert.AreEqual(50, host.Keys.Count);
		Assert.AreEqual(published + 1, host.States.Count);
	}

	[TestMethod]
	public void ReportInterimItems_FromAnotherThread_AppliesOnTheDispatcherThread()
	{
		var provider = new ScriptedQuickPickProvider();
		var queries = new InterimQueries(provider);

		using var host = new QuickPickTestHost(provider);
		var changeThreads = new List<int>();

		host.Controller.Open();
		host.Controller.Changed += (_, _) => changeThreads.Add(Environment.CurrentManagedThreadId);

		Task.Run(() => queries.Report(["a", "b"])).GetAwaiter().GetResult();
		host.Dispatcher.PumpUntil(() => host.Keys.Count == 2);

		Assert.IsTrue(changeThreads.All(thread => thread == Environment.CurrentManagedThreadId));
		Assert.IsNotEmpty(changeThreads);
	}

	[TestMethod]
	public void ReportInterimItems_KeepsTheActiveItemWhileMoreItemsArrive()
	{
		var provider = new ScriptedQuickPickProvider();
		var queries = new InterimQueries(provider);

		using var host = new QuickPickTestHost(provider);

		host.Controller.Open();
		queries.Report(["a", "b", "c"]);
		host.Dispatcher.PumpUntil(() => host.Keys.Count == 3);
		host.Controller.MoveActiveRow(1);

		queries.Report(["z", "a", "b", "c"]);
		host.Dispatcher.PumpUntil(() => host.Keys.Count == 4);

		Assert.AreEqual("b", host.Controller.State.ActiveItem!.Key);
	}

	[TestMethod]
	public void ReportInterimItems_TheAnswerKeepsTheItemTheUserMovedTo()
	{
		var provider = new ScriptedQuickPickProvider();
		var queries = new InterimQueries(provider);

		using var host = new QuickPickTestHost(provider);

		host.Controller.Open();
		queries.Report(["a", "b", "c"]);
		host.Dispatcher.PumpUntil(() => host.Keys.Count == 3);
		host.Controller.MoveActiveRow(2);

		queries.Release(["z", "a", "b", "c"]);
		host.Dispatcher.PumpUntil(() => host.Keys.Count == 4);

		Assert.AreEqual("c", host.Controller.State.ActiveItem!.Key);
	}

	[TestMethod]
	public void ReportInterimItems_TheAnswerKeepsTheItemTheUserMovedToAfterALaterInterimList()
	{
		var provider = new ScriptedQuickPickProvider();
		var queries = new InterimQueries(provider);

		using var host = new QuickPickTestHost(provider);

		host.Controller.Open();
		queries.Report(["a", "b", "c"]);
		host.Dispatcher.PumpUntil(() => host.Keys.Count == 3);
		host.Controller.MoveActiveRow(2);

		queries.Report(["a", "b", "c", "d"]);
		host.Dispatcher.PumpUntil(() => host.Keys.Count == 4);

		Assert.AreEqual("c", host.Controller.State.ActiveItem!.Key);

		queries.Release(["z", "a", "b", "c", "d"]);
		host.Dispatcher.PumpUntil(() => host.Keys.Count == 5);

		Assert.AreEqual("c", host.Controller.State.ActiveItem!.Key);
	}

	[TestMethod]
	public void ReportInterimItems_TheAnswerOfANewTextStartsOnTheFirstItemEvenAfterTheUserMoved()
	{
		var provider = new ScriptedQuickPickProvider();
		var queries = new InterimQueries(provider);

		using var host = new QuickPickTestHost(provider);

		host.Controller.Open();
		queries.Report(["a", "b", "c"]);
		host.Dispatcher.PumpUntil(() => host.Keys.Count == 3);
		host.Controller.MoveActiveRow(2);

		host.Controller.SetText("x");
		host.PassDebounce();

		queries.Report(["x1", "x2"], query: 1);
		host.Dispatcher.PumpUntil(() => host.Keys.Count == 2);

		queries.Release(["x0", "x1", "x2"], query: 1);
		host.Dispatcher.PumpUntil(() => host.Keys.Count == 3);

		Assert.AreEqual("x0", host.Controller.State.ActiveItem!.Key);
	}

	[TestMethod]
	public void Refresh_DuringAStreamedQuery_KeepsTheActiveItemThroughTheInterimListAndTheAnswer()
	{
		var provider = new ScriptedQuickPickProvider();
		var queries = new InterimQueries(provider);

		using var host = new QuickPickTestHost(provider);

		host.Controller.Open();
		queries.Release(["a", "b", "c"]);
		host.Dispatcher.PumpUntil(() => host.Keys.Count == 3);
		host.Controller.MoveActiveRow(2);

		Assert.AreEqual("c", host.Controller.State.ActiveItem!.Key);

		host.Controller.Refresh();
		host.Dispatcher.PumpUntil(() => queries.Count == 2);
		queries.Report(["a", "b", "c", "d"], query: 1);
		host.Dispatcher.PumpUntil(() => host.Keys.Count == 4);

		Assert.AreEqual("c", host.Controller.State.ActiveItem!.Key);

		queries.Release(["a", "b", "c", "d", "e"]);
		host.Dispatcher.PumpUntil(() => host.Keys.Count == 5);

		Assert.AreEqual("c", host.Controller.State.ActiveItem!.Key);
	}

	[TestMethod]
	public void ReportInterimItems_TheAnswerStartsOnTheFirstItemWhenTheUserDidNotMove()
	{
		var provider = new ScriptedQuickPickProvider();
		var queries = new InterimQueries(provider);

		using var host = new QuickPickTestHost(provider);

		host.Controller.Open();
		queries.Report(["a", "b"]);
		host.Dispatcher.PumpUntil(() => host.Keys.Count == 2);

		Assert.AreEqual("a", host.Controller.State.ActiveItem!.Key);

		queries.Release(["z", "a", "b"]);
		host.Dispatcher.PumpUntil(() => host.Keys.Count == 3);

		Assert.AreEqual("z", host.Controller.State.ActiveItem!.Key);
	}

	[TestMethod]
	public void ReportInterimItems_TheFirstListStartsOnTheItemTheModeNames()
	{
		var provider = new ScriptedQuickPickProvider { InitialActiveKey = "b" };
		var queries = new InterimQueries(provider);

		using var host = new QuickPickTestHost(provider);

		host.Controller.Open();
		queries.Report(["a", "b"]);
		host.Dispatcher.PumpUntil(() => host.Keys.Count == 2);

		Assert.AreEqual("b", host.Controller.State.ActiveItem!.Key);
	}

	[TestMethod]
	public void AcceptAsync_AfterAnInterimList_WaitsForTheAnswerAndAcceptsItsActiveItem()
	{
		var provider = new ScriptedQuickPickProvider();
		var queries = new InterimQueries(provider);

		using var host = new QuickPickTestHost(provider);

		host.Controller.Open();
		queries.Report(["a", "b"]);
		host.Dispatcher.PumpUntil(() => host.Keys.Count == 2);

		Task<bool> accept = host.Controller.AcceptAsync();

		host.Dispatcher.PumpUntilIdle();

		Assert.IsFalse(accept.IsCompleted);
		Assert.IsEmpty(provider.Accepted);

		queries.Release(["z", "a", "b"]);
		host.Dispatcher.PumpUntil(() => accept.IsCompleted);

		Assert.IsTrue(accept.Result);
		Assert.AreEqual("z", provider.Accepted.Single().Key);
	}

	[TestMethod]
	public void ReportInterimItems_AfterTheSessionEnded_IsIgnored()
	{
		var provider = new ScriptedQuickPickProvider();
		var queries = new InterimQueries(provider);

		using var host = new QuickPickTestHost(provider);

		host.Controller.Open();
		host.Controller.Dismiss();

		queries.Report(["a"]);
		host.Dispatcher.PumpUntilIdle();

		Assert.IsFalse(host.Controller.State.IsOpen);
		Assert.IsEmpty(host.Faults);
	}
}
