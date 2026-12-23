namespace Nickelony.Toolkit.AsyncCoordination.Tests;

/// <summary>
/// Covers the stop gate's admission, completion, memoized stop and refusal of a stop from inside an operation.
/// </summary>
[TestClass]
public sealed class StopGateTests
{
	private readonly object _syncRoot = new();

	private IReadOnlyList<Task> _builtFrom = [];
	private int _builds;

	[TestMethod]
	public void Admit_TracksTheOperationUntilItCompletes()
	{
		var gate = new StopGate<Task>(_syncRoot, owner: this);

		Task operation = NewOperation();
		IReadOnlyList<Task> inFlight;

		AdmitFromAnotherFlow(gate, operation);

		lock (_syncRoot)
			BeginStop(gate, out inFlight);

		Assert.HasCount(1, inFlight);
		Assert.AreSame(operation, inFlight[0]);
	}

	[TestMethod]
	public void Complete_RemovesTheOperationFromTheStopSnapshot()
	{
		var gate = new StopGate<Task>(_syncRoot, owner: this);

		Task operation = Task.CompletedTask;
		IReadOnlyList<Task> inFlight;

		lock (_syncRoot)
		{
			gate.Admit(operation);
			gate.Complete(operation);
			BeginStop(gate, out inFlight);
		}

		Assert.IsEmpty(inFlight);
	}

	[TestMethod]
	public void Admit_AfterTheStopBegan_ThrowsNamingTheOwnerAndTracksNothing()
	{
		var gate = new StopGate<Task>(_syncRoot, owner: this);
		IReadOnlyList<Task> inFlight;

		lock (_syncRoot)
		{
			BeginStop(gate, out _);

			ObjectDisposedException exception = Assert.ThrowsExactly<ObjectDisposedException>(() => gate.Admit(Task.CompletedTask));

			Assert.Contains(nameof(StopGateTests), exception.ObjectName ?? string.Empty);

			BeginStop(gate, out inFlight);
		}

		Assert.IsEmpty(inFlight);
	}

	[TestMethod]
	public void TryStop_WhenTheBuilderRequestsAStop_ThrowsInsteadOfStartingASecondStop()
	{
		var gate = new StopGate<Task>(_syncRoot, owner: this);

		lock (_syncRoot)
		{
			InvalidOperationException thrown = Assert.ThrowsExactly<InvalidOperationException>(() =>
				gate.TryStop(
					operations =>
					{
						gate.TryStop(static _ => Task.CompletedTask, out _);
						return Task.CompletedTask;
					},

					out _
				)
			);

			Assert.Contains("cannot request a stop", thrown.Message);
			Assert.IsTrue(gate.IsStopping);
		}
	}

	[TestMethod]
	public void TryStop_FirstCall_BeginsTheStopWithNoOperationsInFlight()
	{
		var gate = new StopGate<Task>(_syncRoot, owner: this);

		lock (_syncRoot)
		{
			Assert.IsFalse(gate.IsStopping);

			bool began = BeginStop(gate, out IReadOnlyList<Task> operations);

			Assert.IsTrue(began);
			Assert.IsEmpty(operations);
			Assert.IsTrue(gate.IsStopping);
		}
	}

	[TestMethod]
	public void TryStop_FirstCall_BuildsTheStopTaskFromTheInFlightOperationsAndMemoizesIt()
	{
		var gate = new StopGate<Task>(_syncRoot, owner: this);

		Task operation = NewOperation();
		Task stopTask = Task.FromResult(1);

		AdmitFromAnotherFlow(gate, operation);

		lock (_syncRoot)
		{
			bool began = gate.TryStop(operations => CountBuild(operations, stopTask), out Task result);

			Assert.IsTrue(began);
			Assert.AreSame(stopTask, result);
			Assert.IsTrue(gate.IsStopping);
		}

		Assert.AreEqual(1, _builds);
		Assert.AreSame(operation, _builtFrom.Single());
	}

	[TestMethod]
	public void TryStop_SecondCall_ReturnsTheFirstStopTaskAndDoesNotRunTheBuilder()
	{
		var gate = new StopGate<Task>(_syncRoot, owner: this);
		Task stopTask = NewOperation();

		lock (_syncRoot)
		{
			gate.TryStop(operations => CountBuild(operations, stopTask), out _);

			bool began = gate.TryStop(operations => CountBuild(operations, Task.CompletedTask), out Task second);

			Assert.IsFalse(began);
			Assert.AreSame(stopTask, second);
		}

		Assert.AreEqual(1, _builds);
	}

	[TestMethod]
	public void TryStop_WhenTheBuilderThrows_RethrowsKeepsRefusingOperationsAndMemoizesTheFailure()
	{
		var gate = new StopGate<Task>(_syncRoot, owner: this);
		var failure = new FormatException("builder failed");

		lock (_syncRoot)
		{
			FormatException thrown = Assert.ThrowsExactly<FormatException>(() => gate.TryStop(_ => throw failure, out _));

			Assert.AreSame(failure, thrown);
			Assert.IsTrue(gate.IsStopping);
			Assert.ThrowsExactly<ObjectDisposedException>(() => gate.Admit(NewOperation()));

			Assert.IsFalse(gate.TryStop(_ => Task.CompletedTask, out Task memoized));
			Assert.IsTrue(memoized.IsFaulted);
			Assert.AreSame(failure, memoized.Exception!.InnerException);
		}
	}

	[TestMethod]
	public void TryStop_WhenTheBuilderReturnsNull_ThrowsAndMemoizesTheFailure()
	{
		var gate = new StopGate<Task>(_syncRoot, owner: this);

		lock (_syncRoot)
		{
			Assert.ThrowsExactly<InvalidOperationException>(() => gate.TryStop(_ => null!, out _));

			Assert.IsFalse(gate.TryStop(_ => Task.CompletedTask, out Task memoized));
			Assert.IsTrue(memoized.IsFaulted);
		}
	}

	[TestMethod]
	public void TryStop_FromTheFlowOfAnOperationInFlight_ThrowsAndRunsNoBuilder()
	{
		var gate = new StopGate<Task>(_syncRoot, owner: this);
		Task operation = NewOperation();

		Task.Run(() =>
			{
				lock (_syncRoot)
				{
					gate.Admit(operation);

					Assert.ThrowsExactly<InvalidOperationException>(() =>
						gate.TryStop(operations => CountBuild(operations, Task.CompletedTask), out _)
					);
				}
			})
			.GetAwaiter()
			.GetResult();

		IReadOnlyList<Task> inFlight;

		lock (_syncRoot)
		{
			Assert.IsFalse(gate.IsStopping);

			// The refused call began no stop, so a stop from outside the operation still begins and waits for the operation.
			Assert.IsTrue(BeginStop(gate, out inFlight));
		}

		Assert.AreEqual(0, _builds);
		Assert.AreSame(operation, inFlight.Single());
	}

	[TestMethod]
	public void TryStop_WithoutTheOwnersLock_ThrowsAndRunsNoBuilder()
	{
		var gate = new StopGate<Task>(_syncRoot, owner: this);

		Assert.ThrowsExactly<InvalidOperationException>(() => gate.TryStop(operations => CountBuild(operations, Task.CompletedTask), out _));

		Assert.AreEqual(0, _builds);
	}

	[TestMethod]
	public void ThrowIfStopping_BeforeTheStop_DoesNothing()
	{
		var gate = new StopGate<Task>(_syncRoot, owner: this);

		lock (_syncRoot)
			gate.ThrowIfStopping();
	}

	[TestMethod]
	public void ThrowIfStopping_AfterTheStopBegan_Throws()
	{
		var gate = new StopGate<Task>(_syncRoot, owner: this);

		lock (_syncRoot)
		{
			BeginStop(gate, out _);
			Assert.ThrowsExactly<ObjectDisposedException>(() => gate.ThrowIfStopping());
		}
	}

	[TestMethod]
	public void TryStop_FromAFlowThatTheOperationStarted_Throws()
	{
		var gate = new StopGate<Task>(_syncRoot, owner: this);

		Task operation = NewOperation();
		InvalidOperationException? thrown = null;

		Task.Run(async () =>
			{
				lock (_syncRoot)
					gate.Admit(operation);

				// The mark follows the continuation and the work the operation hands to the thread pool.
				await Task.Yield();
				await Task.Run(() => thrown = TryStopFromThisFlow(gate));
			})
			.GetAwaiter()
			.GetResult();

		Assert.IsNotNull(thrown);
	}

	[TestMethod]
	public void TryStop_FromACallbackThatTheOperationRunsInTheContextOfItsOwner_Throws()
	{
		var gate = new StopGate<Task>(_syncRoot, owner: this);
		CallbackContext context = CallbackContext.Capture();
		InvalidOperationException? thrown = null;

		Task.Run(() =>
			{
				lock (_syncRoot)
					gate.Admit(NewOperation());

				context.Run(() => { thrown = TryStopFromThisFlow(gate); });
			})
			.GetAwaiter()
			.GetResult();

		Assert.IsNotNull(thrown);
	}

	[TestMethod]
	public void TryStop_FromTheFlowOfAnOperationInFlightAfterTheStopBegan_StillThrows()
	{
		var gate = new StopGate<Task>(_syncRoot, owner: this);

		Task operation = NewOperation();

		Action insideOperation = Task.Run(() =>
			{
				lock (_syncRoot)
					gate.Admit(operation);

				return gate.Carry(() =>
				{
					InvalidOperationException? refused = TryStopFromThisFlow(gate);

					Assert.IsNotNull(refused);
					Assert.Contains("inside an operation", refused.Message);
				});
			})
			.GetAwaiter()
			.GetResult();

		lock (_syncRoot)
			Assert.IsTrue(BeginStop(gate, out _));

		// The memoized stop task waits for the same operation, so repeating the stop from inside it
		// cannot complete either.
		insideOperation();
	}

	[TestMethod]
	public void TryStop_AfterTheOperationCompleted_BeginsTheStopFromItsFlow()
	{
		var gate = new StopGate<Task>(_syncRoot, owner: this);

		Task operation = NewOperation();
		bool began = false;

		Task.Run(() =>
			{
				lock (_syncRoot)
				{
					gate.Admit(operation);
					gate.Complete(operation);

					began = BeginStop(gate, out _);
				}
			})
			.GetAwaiter()
			.GetResult();

		Assert.IsTrue(began);
	}

	[TestMethod]
	public void TryStop_WhenOnlyTheOuterOperationRemainsInFlight_Throws()
	{
		var gate = new StopGate<Task>(_syncRoot, owner: this);

		Task outer = NewOperation();
		Task inner = NewOperation();

		Task.Run(() =>
			{
				lock (_syncRoot)
				{
					gate.Admit(outer);
					gate.Admit(inner);

					gate.Complete(inner);

					Assert.ThrowsExactly<InvalidOperationException>(() => gate.TryStop(static _ => Task.CompletedTask, out _));
				}
			})
			.GetAwaiter()
			.GetResult();
	}

	[TestMethod]
	public async Task TryStop_FromTheCallerOfTheAdmittingMethod_BeginsTheStopWhileTheOperationRuns()
	{
		var gate = new StopGate<Task>(_syncRoot, owner: this);

		Task operation = NewOperation();
		IReadOnlyList<Task> inFlight;

		await AdmitInAnAsyncMethod(gate, operation);

		lock (_syncRoot)
			Assert.IsTrue(BeginStop(gate, out inFlight));

		Assert.AreSame(operation, inFlight.Single());
	}

	[TestMethod]
	public void TryStop_ForAnOperationOfAnotherGate_BeginsTheStop()
	{
		var gate = new StopGate<Task>(_syncRoot, owner: this);
		object otherSyncRoot = new();
		var otherGate = new StopGate<Task>(otherSyncRoot, owner: this);
		bool began = false;

		Task.Run(() =>
			{
				lock (_syncRoot)
					gate.Admit(NewOperation());

				lock (otherSyncRoot)
					began = BeginStop(otherGate, out _);
			})
			.GetAwaiter()
			.GetResult();

		Assert.IsTrue(began);
	}

	[TestMethod]
	public void Carry_WhenTheCallingFlowIsInsideNoOperation_ReturnsTheActionItself()
	{
		var gate = new StopGate<Task>(_syncRoot, owner: this);
		Assert.AreSame(DoNothing, gate.Carry(DoNothing));
	}

	[TestMethod]
	public void Carry_OnAThreadThatDoesNotFlowTheContext_RestoresTheMarkOnlyForTheAction()
	{
		var gate = new StopGate<Task>(_syncRoot, owner: this);

		Task operation = NewOperation();

		InvalidOperationException? inside = null;
		InvalidOperationException? after = null;

		Action carried = Task.Run(() =>
			{
				lock (_syncRoot)
					gate.Admit(operation);

				return gate.Carry(() => inside = TryStopFromThisFlow(gate));
			})
			.GetAwaiter()
			.GetResult();

		// A dispatcher that queues the action to a thread of its own may not flow the execution context.
		var thread = new Thread(() =>
		{
			carried();
			after = TryStopFromThisFlow(gate);
		});

		using (ExecutionContext.SuppressFlow())
			thread.Start();

		thread.Join();

		Assert.IsNotNull(inside);
		Assert.IsNull(after);
	}

	[TestMethod]
	public void Carry_InsideAnotherOperationsFlow_RestoresThatOperationsMarkAfterTheAction()
	{
		var gate = new StopGate<Task>(_syncRoot, owner: this);

		Task carriedOperation = NewOperation();
		Task flowOperation = NewOperation();

		InvalidOperationException? inside = null;
		InvalidOperationException? after = null;

		Action carried = Task.Run(() =>
			{
				lock (_syncRoot)
					gate.Admit(carriedOperation);

				return gate.Carry(() => inside = TryStopFromThisFlow(gate));
			})
			.GetAwaiter()
			.GetResult();

		Task.Run(() =>
			{
				lock (_syncRoot)
					gate.Admit(flowOperation);

				carried();
				after = TryStopFromThisFlow(gate);
			})
			.GetAwaiter()
			.GetResult();

		// The carried action restores the mark the flow had before it, not an empty one, so the flow's own operation still refuses a stop.
		Assert.IsNotNull(inside);
		Assert.IsNotNull(after);
	}

	[TestMethod]
	public void StateMembers_WithoutTheOwnersLock_Throw()
	{
		var gate = new StopGate<Task>(_syncRoot, owner: this);
		Task operation = NewOperation();

		Assert.ThrowsExactly<InvalidOperationException>(() => _ = gate.IsStopping);
		Assert.ThrowsExactly<InvalidOperationException>(() => gate.ThrowIfStopping());
		Assert.ThrowsExactly<InvalidOperationException>(() => gate.Admit(operation));
		Assert.ThrowsExactly<InvalidOperationException>(() => gate.Complete(operation));
		Assert.ThrowsExactly<InvalidOperationException>(() => gate.TryStop(static _ => Task.CompletedTask, out _));
	}

	[TestMethod]
	public void Admit_WithoutTheOwnersLock_TracksNothing()
	{
		var gate = new StopGate<Task>(_syncRoot, owner: this);

		Assert.ThrowsExactly<InvalidOperationException>(() => gate.Admit(NewOperation()));

		IReadOnlyList<Task> inFlight;

		lock (_syncRoot)
			BeginStop(gate, out inFlight);

		Assert.IsEmpty(inFlight);
	}

	[TestMethod]
	public void PublicMembers_GivenNull_ThrowArgumentNullException()
	{
		var gate = new StopGate<Task>(_syncRoot, owner: this);

		Assert.ThrowsExactly<ArgumentNullException>(() => new StopGate<Task>(null!, owner: this));
		Assert.ThrowsExactly<ArgumentNullException>(() => new StopGate<Task>(_syncRoot, owner: null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => gate.Carry(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => gate.TryStop(null!, out _));

		lock (_syncRoot)
		{
			Assert.ThrowsExactly<ArgumentNullException>(() => gate.Admit(null!));
			Assert.ThrowsExactly<ArgumentNullException>(() => gate.Complete(null!));
		}
	}

	// A flow the mark of an operation does not reach, as the owner's asynchronous methods keep the mark out of their callers.
	private void AdmitFromAnotherFlow(StopGate<Task> gate, Task operation)
	{
		Task.Run(() =>
			{
				lock (_syncRoot)
					gate.Admit(operation);
			})
			.GetAwaiter()
			.GetResult();
	}

	private async Task AdmitInAnAsyncMethod(StopGate<Task> gate, Task operation)
	{
		lock (_syncRoot)
			gate.Admit(operation);

		await Task.Yield();
	}

	private static void DoNothing() { }

	// Begins the stop with a builder that keeps the operations it receives and finishes at once.
	private static bool BeginStop(StopGate<Task> gate, out IReadOnlyList<Task> operations)
	{
		IReadOnlyList<Task> handedOver = [];

		bool began = gate.TryStop(
			received =>
			{
				handedOver = received;
				return Task.CompletedTask;
			},

			out _
		);

		operations = handedOver;

		return began;
	}

	private InvalidOperationException? TryStopFromThisFlow(StopGate<Task> gate)
	{
		lock (_syncRoot)
		{
			try
			{
				gate.TryStop(static _ => Task.CompletedTask, out _);
			}
			catch (InvalidOperationException exception)
			{
				return exception;
			}
		}

		return null;
	}

	private Task CountBuild(IReadOnlyList<Task> operations, Task stopTask)
	{
		_builds++;

		_builtFrom = operations;

		return stopTask;
	}

	private static Task NewOperation() => new TaskCompletionSource().Task;
}
