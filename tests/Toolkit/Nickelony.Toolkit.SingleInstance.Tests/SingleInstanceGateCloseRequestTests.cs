namespace Nickelony.Toolkit.SingleInstance.Tests;

/// <summary>
/// Covers how a gate answers a request to close, in one process, and the shape of the request and its decision.
/// </summary>
[TestClass]
public sealed class SingleInstanceGateCloseRequestTests
{
	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	private static string NewName() => FakeApplicationProcess.NewAppName();

	private static SingleInstanceCloseRequest Request(string name, string? reason = null)
	{
		return new()
		{
			AppNames = [name],
			Reason = reason,
			AnswerTimeout = TimeSpan.FromSeconds(10),
			ExitTimeout = TimeSpan.FromSeconds(10),
		};
	}

	[TestMethod]
	public async Task CloseAsync_OfAGateThatAgrees_RunsItsExitAfterTheAnswerAndReleasesTheName()
	{
		string name = NewName();
		SingleInstanceGate? gate = null;

		var exited = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		int exits = 0;

		gate = OwnedGate.Acquire(
			name,
			new SingleInstanceGateOptions
			{
				HandleCloseRequestAsync = (_, _) =>
					Task.FromResult(
						SingleInstanceCloseDecision.Agree(() =>
						{
							Interlocked.Increment(ref exits);
							gate!.Dispose();
							exited.SetResult();
						})
					),
			}
		);

		SingleInstanceCloseResult result = await SingleInstanceCloser.CloseAsync(Request(name), Token);
		await exited.Task.WaitAsync(TimeSpan.FromSeconds(10), Token);

		Assert.AreEqual(SingleInstanceCloseOutcome.Closed, result.Answers.Single().Outcome);
		Assert.AreEqual(1, exits);
	}

	[TestMethod]
	public async Task CloseAsync_PassesTheReasonToTheHandler()
	{
		string name = NewName();
		string? seen = null;

		SingleInstanceGate gate = OwnedGate.Acquire(
			name,
			new SingleInstanceGateOptions
			{
				HandleCloseRequestAsync = (reason, _) =>
				{
					seen = reason;
					return Task.FromResult(SingleInstanceCloseDecision.Refuse("busy"));
				},
			}
		);

		using (gate)
		{
			SingleInstanceCloseResult result = await SingleInstanceCloser.CloseAsync(Request(name, "Updating to 2.1"), Token);

			Assert.AreEqual("Updating to 2.1", seen);
			Assert.AreEqual("busy", result.Refusals.Single().Reason);
		}
	}

	[TestMethod]
	public async Task CloseAsync_WithoutAReason_PassesAnEmptyReasonToTheHandlerAndNeverNull()
	{
		string name = NewName();
		string? seen = null;

		SingleInstanceGate gate = OwnedGate.Acquire(
			name,
			new SingleInstanceGateOptions
			{
				HandleCloseRequestAsync = (reason, _) =>
				{
					seen = reason;
					return Task.FromResult(SingleInstanceCloseDecision.Refuse());
				},
			}
		);

		using (gate)
		{
			await SingleInstanceCloser.CloseAsync(Request(name), Token);

			Assert.AreEqual(string.Empty, seen);
		}
	}

	[TestMethod]
	public async Task CloseAsync_CutsAReasonPastTheBoundToTheBound()
	{
		string name = NewName();
		string? seen = null;

		SingleInstanceGate gate = OwnedGate.Acquire(
			name,
			new SingleInstanceGateOptions
			{
				HandleCloseRequestAsync = (reason, _) =>
				{
					seen = reason;
					return Task.FromResult(SingleInstanceCloseDecision.Refuse());
				},
			}
		);

		using (gate)
		{
			await SingleInstanceCloser.CloseAsync(Request(name, new string('x', 10_000)), Token);
			Assert.AreEqual(4096, seen!.Length);
		}
	}

	[TestMethod]
	public async Task CloseAsync_OfAHandlerThatThrows_IsRefusedWithTheMessageAndTheFaultIsReported()
	{
		string name = NewName();
		List<Exception> faults = [];

		SingleInstanceGate gate = OwnedGate.Acquire(
			name,
			new SingleInstanceGateOptions
			{
				ReportFault = faults.Add,
				HandleCloseRequestAsync = (_, _) => throw new InvalidOperationException("The document store is locked."),
			}
		);

		using (gate)
		{
			SingleInstanceCloseResult result = await SingleInstanceCloser.CloseAsync(Request(name), Token);

			SingleInstanceCloseAnswer refusal = result.Refusals.Single();

			Assert.AreEqual("The document store is locked.", refusal.Reason);
			Assert.IsFalse(result.CanProceed);
			Assert.IsInstanceOfType<InvalidOperationException>(faults.Single());
		}
	}

	[TestMethod]
	public async Task CloseAsync_WithADispatcher_RunsTheHandlerAndTheExitOnTheDispatcher()
	{
		string name = NewName();

		var dispatcher = new RecordingUiDispatcher();
		var exited = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		SingleInstanceGate gate = OwnedGate.Acquire(
			name,
			new SingleInstanceGateOptions
			{
				Dispatcher = dispatcher,
				HandleCloseRequestAsync = (_, _) => Task.FromResult(SingleInstanceCloseDecision.Agree(() => exited.SetResult())),
			}
		);

		using (gate)
		{
			SingleInstanceCloseResult answered = await SingleInstanceCloser.CloseAsync(
				Request(name) with
				{
					ExitTimeout = TimeSpan.FromMilliseconds(300),
				},

				Token
			);

			await exited.Task.WaitAsync(TimeSpan.FromSeconds(10), Token);

			Assert.AreEqual(
				SingleInstanceCloseOutcome.StillRunning,
				answered.Answers.Single().Outcome,
				"The gate stays open until the exit action disposes it."
			);

			Assert.IsTrue(dispatcher.PostCount >= 2, "The handler and the exit action both ran through the dispatcher.");
		}
	}

	[TestMethod]
	public async Task Dispose_CancelsTheTokenOfAHandlerThatIsWaitingForTheUser()
	{
		string name = NewName();

		var handlerStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var handlerToken = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);

		SingleInstanceGate gate = OwnedGate.Acquire(
			name,
			new SingleInstanceGateOptions
			{
				HandleCloseRequestAsync = async (_, cancellationToken) =>
				{
					handlerToken.SetResult(cancellationToken);
					handlerStarted.SetResult();

					await Task.Delay(Timeout.Infinite, cancellationToken);

					return SingleInstanceCloseDecision.Refuse();
				},
			}
		);

		Task<SingleInstanceCloseResult> pending = SingleInstanceCloser.CloseAsync(
			Request(name) with
			{
				AnswerTimeout = TimeSpan.FromSeconds(5),
			},

			Token
		);

		await handlerStarted.Task.WaitAsync(TimeSpan.FromSeconds(10), Token);

		gate.Dispose();

		Assert.IsTrue((await handlerToken.Task).IsCancellationRequested);
		Assert.AreNotEqual(SingleInstanceCloseOutcome.Closed, (await pending).Answers.Single().Outcome);
	}

	[TestMethod]
	public async Task Acquire_WithACloseHandler_StillTakesTheHandOverOfACommandLine()
	{
		string name = NewName();
		var received = new TaskCompletionSource<IReadOnlyList<string>>(TaskCreationOptions.RunContinuationsAsynchronously);

		SingleInstanceGate gate = OwnedGate.Acquire(
			name,
			new SingleInstanceGateOptions
			{
				HandleArguments = received.SetResult,
				HandleCloseRequestAsync = (_, _) => Task.FromResult(SingleInstanceCloseDecision.Refuse()),
			}
		);

		using (gate)
		{
			Assert.AreEqual(SingleInstanceSendOutcome.Delivered, await SingleInstanceGate.SendAsync(name, ["a.prj2"], Token));
			Assert.AreSequenceEqual(["a.prj2"], [.. await received.Task]);
		}
	}

	[TestMethod]
	public async Task CloseAsync_OfSeveralNames_AnswersEachInTheOrderOfTheRequest()
	{
		SingleInstanceCloseResult result = await SingleInstanceCloser.CloseAsync(
			new SingleInstanceCloseRequest { AppNames = [NewName(), NewName(), NewName()] },
			Token
		);

		Assert.AreEqual(3, result.Answers.Count);
		Assert.IsTrue(result.Answers.All(answer => answer.Outcome == SingleInstanceCloseOutcome.NotRunning));
	}

	[TestMethod]
	public async Task CloseAsync_WithATokenCanceledBeforeTheCall_ReportsCanceledForEveryName()
	{
		using var canceled = new CancellationTokenSource();
		await canceled.CancelAsync();

		SingleInstanceCloseResult result = await SingleInstanceCloser.CloseAsync(Request(NewName()), canceled.Token);

		Assert.AreEqual(SingleInstanceCloseOutcome.Canceled, result.Answers.Single().Outcome);
		Assert.IsFalse(result.CanProceed);
	}

	[TestMethod]
	public async Task CloseAsync_WithoutANameOrWithABadOne_Throws()
	{
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => SingleInstanceCloser.CloseAsync(null!, Token));

		await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
			SingleInstanceCloser.CloseAsync(new SingleInstanceCloseRequest { AppNames = [] }, Token)
		);

		await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
			SingleInstanceCloser.CloseAsync(new SingleInstanceCloseRequest { AppNames = ["bad name!"] }, Token)
		);
	}

	[TestMethod]
	public void Request_WithATimeoutThatIsNotPositive_Throws()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			_ = new SingleInstanceCloseRequest { AppNames = ["a"], AnswerTimeout = TimeSpan.Zero }
		);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			_ = new SingleInstanceCloseRequest { AppNames = ["a"], ExitTimeout = TimeSpan.FromSeconds(-1) }
		);
	}

	[TestMethod]
	public void Decision_OfAnAgreementWithoutAnExit_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => SingleInstanceCloseDecision.Agree(null!));

	[TestMethod]
	public void Decision_OfARefusal_CarriesItsReason()
	{
		Assert.IsFalse(SingleInstanceCloseDecision.Refuse("unsaved").Agreed);
		Assert.AreEqual("unsaved", SingleInstanceCloseDecision.Refuse("unsaved").Reason);
		Assert.IsNull(SingleInstanceCloseDecision.Refuse().Reason);
		Assert.IsTrue(SingleInstanceCloseDecision.Agree(static () => { }).Agreed);
	}

	[TestMethod]
	public void Result_ThatHoldsOnlyClosedAndNotRunning_CanProceed()
	{
		var result = new SingleInstanceCloseResult([
			new SingleInstanceCloseAnswer("a", SingleInstanceCloseOutcome.Closed),
			new SingleInstanceCloseAnswer("b", SingleInstanceCloseOutcome.NotRunning),
		]);

		Assert.IsTrue(result.CanProceed);
		Assert.IsEmpty(result.StillOpen);
		Assert.IsEmpty(result.Refusals);
	}
}
