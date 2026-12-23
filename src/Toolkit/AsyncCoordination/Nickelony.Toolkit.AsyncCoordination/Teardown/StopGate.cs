using Nickelony.Toolkit.AsyncCoordination.Callbacks;

namespace Nickelony.Toolkit.AsyncCoordination.Teardown;

/// <summary>
/// Admits operations until its owner stops, tracks the operations in flight, memoizes the owner's stop task,
/// and refuses a stop requested from inside an operation.
/// </summary>
/// <typeparam name="TOperation">The owner's operation type. Operations compare by reference.</typeparam>
/// <remarks>
/// <para>
/// The gate has no lock of its own. The owner passes the lock that already orders
/// its other state, and every member that reads or changes the gate's state requires the caller to hold
/// it and throws <see cref="InvalidOperationException"/> otherwise, so admitting an operation, changing other owner
/// state and checking for a stop are one atomic step.
/// </para>
/// <para>
/// The gate holds the state every owner that stops this way needs. Each owner keeps its own teardown: what it awaits,
/// releases and disposes once the in-flight operations have completed.
/// </para>
/// <para>
/// A stop waits for every in-flight operation, so a stop requested from inside one of them can never complete.
/// How the flow of an operation carries that rule is described at <see cref="Admit"/>.
/// </para>
/// </remarks>
public sealed class StopGate<TOperation>
	where TOperation : class
{
	private readonly object _syncRoot;
	private readonly object _owner;
	private readonly HashSet<TOperation> _operations = new(ReferenceEqualityComparer.Instance);
	private readonly ReentryMark<OperationScope> _scope = new();

	private Task? _stopTask;
	private bool _stopping;

	/// <summary>Creates a gate that orders its state under the owner's lock.</summary>
	/// <param name="syncRoot">
	/// The owner's lock, a <see cref="Monitor"/> lock taken with <c>lock</c>, held by the caller of every member
	/// except <see cref="Carry"/>.
	/// </param>
	/// <param name="owner">The owner that the <see cref="ObjectDisposedException"/> of a stopped gate names.</param>
	/// <exception cref="ArgumentNullException"><paramref name="syncRoot"/> or <paramref name="owner"/> is <see langword="null"/>.</exception>
	public StopGate(object syncRoot, object owner)
	{
		ArgumentNullException.ThrowIfNull(syncRoot);
		ArgumentNullException.ThrowIfNull(owner);

		_syncRoot = syncRoot;
		_owner = owner;
	}

	/// <summary>Whether the owner began stopping.</summary>
	/// <exception cref="InvalidOperationException">The caller does not hold the owner's lock.</exception>
	public bool IsStopping
	{
		get
		{
			RequireLockHeld();
			return _stopping;
		}
	}

	/// <summary>Throws when the owner began stopping.</summary>
	/// <exception cref="ObjectDisposedException">The owner began stopping, and the exception names it.</exception>
	/// <exception cref="InvalidOperationException">The caller does not hold the owner's lock.</exception>
	public void ThrowIfStopping()
	{
		RequireLockHeld();

		ObjectDisposedException.ThrowIf(_stopping, _owner);
	}

	/// <summary>
	/// Registers an operation that the stop waits for and marks the calling flow as running inside it.
	/// </summary>
	/// <param name="operation">The operation to track until <see cref="Complete"/>.</param>
	/// <exception cref="ObjectDisposedException">The owner began stopping, and the exception names it.</exception>
	/// <exception cref="InvalidOperationException">The caller does not hold the owner's lock.</exception>
	/// <remarks>
	/// <para>
	/// A caller that already acquired a resource for the operation checks for a stop earlier
	/// in the same critical section, because a throw here would leave the resource held.
	/// </para>
	/// <para>
	/// The mark stays in the flow that continues the caller's asynchronous method. It does not reach the caller
	/// of that method.
	/// </para>
	/// <para>
	/// <see cref="TryStop"/> throws for a caller whose flow carries the mark of an operation
	/// still in flight. The mark reaches everything the operation starts, a <see cref="Task.Run(Action)"/> included,
	/// and everything that runs on a thread while the marked code is on its stack. A stop requested after the operation
	/// completed is not affected.
	/// </para>
	/// <para>
	/// An owner that hands work to a dispatcher that may not flow the execution context wraps
	/// it with <see cref="Carry"/>.
	/// </para>
	/// </remarks>
	public void Admit(TOperation operation)
	{
		ArgumentNullException.ThrowIfNull(operation);

		ThrowIfStopping();

		_operations.Add(operation);
		_scope.Value = new OperationScope(operation, _scope.Value);
	}

	/// <summary>
	/// Wraps an action so that it runs inside the operations the calling flow is inside, on whichever thread runs it.
	/// </summary>
	/// <param name="action">The action to hand to a dispatcher.</param>
	/// <returns>
	/// The action itself when the calling flow is inside no operation; otherwise, a wrapper that restores the mark
	/// around it.
	/// </returns>
	/// <remarks>
	/// A dispatcher that queues the action to a thread of its own, such as a loop that drains a queue, may not flow
	/// the execution context, so the action would not carry the mark that <see cref="Admit"/> set. A stop requested
	/// from that action is as unable to complete as one requested inline.
	/// </remarks>
	public Action Carry(Action action)
	{
		ArgumentNullException.ThrowIfNull(action);

		OperationScope? scope = _scope.Value;

		if (scope is null)
			return action;

		return () =>
		{
			OperationScope? previous = _scope.Value;

			_scope.Value = scope;

			try
			{
				action();
			}
			finally
			{
				_scope.Value = previous;
			}
		};
	}

	/// <summary>Stops tracking an operation that finished.</summary>
	/// <param name="operation">The operation passed to <see cref="Admit"/>.</param>
	/// <exception cref="InvalidOperationException">The caller does not hold the owner's lock.</exception>
	public void Complete(TOperation operation)
	{
		ArgumentNullException.ThrowIfNull(operation);

		RequireLockHeld();

		_operations.Remove(operation);
	}

	/// <summary>
	/// Begins the stop unless one already began, and memoizes the task that <paramref name="createStopTask"/> builds.
	/// </summary>
	/// <param name="createStopTask">
	/// Builds the stop task from the operations in flight. Runs at most once, under the owner's lock.
	/// </param>
	/// <param name="stopTask">
	/// Receives the new stop task when this call began the stop; otherwise, the memoized one.
	/// </param>
	/// <returns><see langword="true"/> when this call began the stop; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="InvalidOperationException">
	/// The caller does not hold the owner's lock, the calling flow runs
	/// inside an operation that is still in flight, <paramref name="createStopTask"/> returned <see langword="null"/>,
	/// or <paramref name="createStopTask"/> requested a stop itself.
	/// </exception>
	/// <remarks>
	/// <para>
	/// A new operation cannot be admitted once this call began the stop, so the operations
	/// handed to <paramref name="createStopTask"/> are the complete set to wait for. The exception for a flow
	/// inside an operation applies to a repeated stop as well, because the memoized stop task
	/// waits for the same operation. A caller that returns the task to its own caller leaves the rest of the teardown
	/// to that caller, which runs it after it releases the lock.
	/// </para>
	/// <para>
	/// An exception from <paramref name="createStopTask"/> reaches the caller, and the gate
	/// keeps refusing new operations. A later call returns a task that faults with the same exception, so a failed stop
	/// is never started a second time.
	/// </para>
	/// </remarks>
	public bool TryStop(Func<IReadOnlyList<TOperation>, Task> createStopTask, out Task stopTask)
	{
		ArgumentNullException.ThrowIfNull(createStopTask);

		RequireLockHeld();

		ThrowIfCalledFromAnOperation();

		if (_stopping)
		{
			// A stop that completed recorded its task before it returned, so a missing task means the builder of the first stop requested a
			// stop itself; starting a second stop would be worse than failing.
			stopTask = _stopTask ?? throw new InvalidOperationException("A stop task builder cannot request a stop.");
			return false;
		}

		_stopping = true;

		try
		{
			stopTask = createStopTask([.. _operations]) ?? throw new InvalidOperationException("The stop task builder returned null.");
		}
		catch (Exception exception)
		{
			_stopTask = Task.FromException(exception);
			throw;
		}

		_stopTask = stopTask;

		return true;
	}

	private void ThrowIfCalledFromAnOperation()
	{
		for (OperationScope? scope = _scope.Value; scope is not null; scope = scope.Outer)
		{
			if (_operations.Contains(scope.Operation))
			{
				throw new InvalidOperationException(
					"A stop or disposal cannot be requested from inside an operation it waits for, because it would wait for that operation. "
						+ "Request it from outside the operation."
				);
			}
		}
	}

	private void RequireLockHeld()
	{
		if (!Monitor.IsEntered(_syncRoot))
			throw new InvalidOperationException("The caller must hold the owner's lock.");
	}

	// The operations a flow runs inside, innermost first. The chain is immutable, so a flow that copies the execution context shares it safely.
	private sealed class OperationScope(TOperation operation, OperationScope? outer)
	{
		internal TOperation Operation { get; } = operation;
		internal OperationScope? Outer { get; } = outer;
	}
}
