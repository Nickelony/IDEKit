using Nickelony.CodeKit.Documents.Views.Coordination;

namespace Nickelony.CodeKit.Documents.Views.Tests;

/// <summary>
/// Covers the section that keeps a coordinator step atomic for a view that completes inside the call and resumes
/// it for one that does not.
/// </summary>
[TestClass]
public sealed class ViewSectionTests
{
	private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(10);

	private sealed class CountingDispatcher
	{
		internal int Actions { get; private set; }

		internal ViewDispatcher Dispatch => new(Run);

		internal Task Run(Action action)
		{
			Actions++;
			action();

			return Task.CompletedTask;
		}
	}

	private static TaskCompletionSource<int> NewGate() => new(TaskCreationOptions.RunContinuationsAsynchronously);

	[TestMethod]
	public async Task RunAsync_ForACallThatCompletedInsideTheAction_RunsItsContinuationInThatAction()
	{
		var dispatcher = new CountingDispatcher();
		List<string> log = [];

		await ViewSection
			.RunAsync(
				dispatcher.Dispatch,

				section =>
				{
					section.Call(new ValueTask<int>(5), result => log.Add($"call:{result}"));
					log.Add("after");
				}
			)
			.ConfigureAwait(false);

		Assert.AreSequenceEqual(["call:5", "after"], log);
		Assert.AreEqual(1, dispatcher.Actions);
	}

	[TestMethod]
	public async Task RunAsync_ForACallThatCompletesLater_RunsItsContinuationInALaterAction()
	{
		var dispatcher = new CountingDispatcher();

		TaskCompletionSource<int> gate = NewGate();
		List<string> log = [];

		Task run = ViewSection.RunAsync(
			dispatcher.Dispatch,

			section =>
			{
				section.Call(new ValueTask<int>(gate.Task), result => log.Add($"call:{result}"));
				log.Add("after");
			}
		);

		Assert.IsFalse(run.IsCompleted);
		Assert.AreSequenceEqual(["after"], log);
		Assert.AreEqual(1, dispatcher.Actions);

		gate.SetResult(7);
		await run.WaitAsync(s_timeout).ConfigureAwait(false);

		Assert.AreSequenceEqual(["after", "call:7"], log);
		Assert.AreEqual(2, dispatcher.Actions);
	}

	[TestMethod]
	public async Task RunAsync_ForAnUntypedCall_RunsItsContinuationInTheSameActionOrALaterOne()
	{
		var dispatcher = new CountingDispatcher();
		var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		List<string> log = [];

		Task run = ViewSection.RunAsync(
			dispatcher.Dispatch,

			section =>
			{
				var view = new FakeDocumentView();

				section.Call(view, startAsync: () => ValueTask.CompletedTask, completed: () => log.Add("completed"), unavailable: _ => log.Add("refused"));
				section.Call(view, startAsync: () => new ValueTask(gate.Task), completed: () => log.Add("later"), unavailable: _ => log.Add("refused"));

				log.Add("after");
			}
		);

		Assert.AreSequenceEqual(["completed", "after"], log);

		gate.SetResult();
		await run.WaitAsync(s_timeout).ConfigureAwait(false);

		Assert.AreSequenceEqual(["completed", "after", "later"], log);
	}

	[TestMethod]
	public async Task IsResumed_IsFalseInTheActionOfTheSectionAndTrueAfterACallThatCompletedLater()
	{
		TaskCompletionSource<int> gate = NewGate();
		List<bool> resumed = [];

		Task run = ViewSection.RunAsync(
			new CountingDispatcher().Dispatch,

			section =>
			{
				section.Call(new ValueTask<int>(1), _ => resumed.Add(section.IsResumed));
				section.Call(new ValueTask<int>(gate.Task), _ => resumed.Add(section.IsResumed));
			}
		);

		gate.SetResult(2);
		await run.WaitAsync(s_timeout).ConfigureAwait(false);

		Assert.AreSequenceEqual([false, true], resumed);
	}

	[TestMethod]
	public async Task Then_WithNoCallPending_RunsAtOnce()
	{
		List<string> log = [];

		await ViewSection
			.RunAsync(
				new CountingDispatcher().Dispatch,

				section =>
				{
					section.Call(new ValueTask<int>(1), _ => log.Add("call"));
					section.Then(() => log.Add("then"));
					log.Add("after");
				}
			)
			.ConfigureAwait(false);

		Assert.AreSequenceEqual(["call", "then", "after"], log);
	}

	[TestMethod]
	public async Task Then_WithACallPending_RunsOnceEveryCallCompleted_InTheOrderOfTheSteps()
	{
		TaskCompletionSource<int> first = NewGate();
		TaskCompletionSource<int> second = NewGate();

		List<string> log = [];

		Task run = ViewSection.RunAsync(
			new CountingDispatcher().Dispatch,

			section =>
			{
				section.Call(new ValueTask<int>(first.Task), _ => log.Add("first"));
				section.Call(new ValueTask<int>(second.Task), _ => log.Add("second"));

				section.Then(() => log.Add("then-1"));
				section.Then(() => log.Add("then-2"));
			}
		);

		first.SetResult(1);
		await Task.Delay(50, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreSequenceEqual(["first"], log, "A step waits for every call started before it.");

		second.SetResult(2);
		await run.WaitAsync(s_timeout).ConfigureAwait(false);

		Assert.AreSequenceEqual(["first", "second", "then-1", "then-2"], log);
	}

	[TestMethod]
	public async Task Then_FromAStep_RunsBeforeTheStepsAlreadyWaiting()
	{
		TaskCompletionSource<int> gate = NewGate();
		TaskCompletionSource<int> nested = NewGate();

		List<string> log = [];

		Task run = ViewSection.RunAsync(
			new CountingDispatcher().Dispatch,

			section =>
			{
				section.Call(new ValueTask<int>(gate.Task), _ => log.Add("call"));

				section.Then(() =>
				{
					log.Add("then-1");
					section.Call(new ValueTask<int>(nested.Task), _ => log.Add("nested-call"));
					section.Then(() => log.Add("nested-then"));
				});

				section.Then(() => log.Add("then-2"));
			}
		);

		gate.SetResult(1);
		nested.SetResult(2);

		await run.WaitAsync(s_timeout).ConfigureAwait(false);

		Assert.AreSequenceEqual(["call", "then-1", "nested-call", "nested-then", "then-2"], log);
	}

	[TestMethod]
	public async Task RunAsync_WhenTheTokenIsCanceledWhileACallIsPending_Throws()
	{
		TaskCompletionSource<int> gate = NewGate();
		using var cancellation = new CancellationTokenSource();

		Task run = ViewSection.RunAsync(
			new CountingDispatcher().Dispatch,
			section => section.Call(new ValueTask<int>(gate.Task), _ => { }),
			cancellation.Token
		);

		await cancellation.CancelAsync().ConfigureAwait(false);

		await Assert.ThrowsAsync<OperationCanceledException>(() => run).ConfigureAwait(false);
	}

	[TestMethod]
	public async Task RunAsync_WhenAPendingCallFaults_ThrowsItsException()
	{
		TaskCompletionSource<int> gate = NewGate();

		Task run = ViewSection.RunAsync(new CountingDispatcher().Dispatch, section => section.Call(new ValueTask<int>(gate.Task), _ => { }));

		gate.SetException(new InvalidOperationException("The view failed."));

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => run).ConfigureAwait(false);
	}

	[TestMethod]
	public async Task RunAsync_WhenACallFaultedInsideTheAction_ThrowsItsException()
	{
		await Assert
			.ThrowsExactlyAsync<InvalidOperationException>(() =>
				ViewSection.RunAsync(
					new CountingDispatcher().Dispatch,
					section => section.Call(ValueTask.FromException<int>(new InvalidOperationException("The view failed.")), _ => { })
				)
			)
			.ConfigureAwait(false);
	}

	public required TestContext TestContext { get; set; }
}
