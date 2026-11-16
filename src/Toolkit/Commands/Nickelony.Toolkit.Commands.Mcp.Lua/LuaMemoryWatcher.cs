using Lua;

namespace Nickelony.Toolkit.Commands.Mcp.Lua;

/// <summary>
/// Cancels a script whose allocation outgrows the bound, which the interpreter cannot report because it counts
/// no allocation.
/// </summary>
/// <remarks>
/// <para>
/// The interpreter calls the hook every few instructions. The watcher reads the thread's allocation there, and the heap
/// only after a probe step of 8 MiB or a sixteenth of the bound, whichever is smaller. A heap above the bound
/// is collected once, and the script ends only if it still lies above the bound, so garbage is not mistaken for growth.
/// </para>
/// <para>
/// The bound is checked between instructions, so an instruction can pass it by allocating: a concatenation that doubles
/// a string takes the heap to twice the string before the next check, and a few doublings can come between two checks.
/// The heap passes the bound by a small factor at most before the script ends.
/// </para>
/// </remarks>
internal sealed class LuaMemoryWatcher
{
	/// <summary>
	/// The instructions between two calls of the hook, which keeps the overshoot of a doubling to a few steps.
	/// </summary>
	private const int HookInterval = 8;

	private const long HeapProbeStepBytes = 8L * 1024 * 1024;

	private readonly long _maxBytes;
	private readonly long _probeStepBytes;
	private readonly long _baselineBytes = GC.GetTotalMemory(forceFullCollection: false);

	private readonly CancellationTokenSource _run;

	private int _threadId;

	private long _allocatedBytes;
	private long _bytesSinceProbe;

	private LuaMemoryWatcher(long maxBytes, CancellationTokenSource run)
	{
		_maxBytes = maxBytes;
		_probeStepBytes = Math.Min(HeapProbeStepBytes, Math.Max(1, maxBytes / 16));
		_run = run;
	}

	/// <summary>Whether the watcher canceled the script because it outgrew the bound.</summary>
	internal bool IsTripped { get; private set; }

	/// <summary>Starts watching the script that a state is about to run.</summary>
	/// <param name="state">The state whose instructions the hook counts.</param>
	/// <param name="maxBytes">How far the managed heap may grow.</param>
	/// <param name="run">The source that ends the script, which the watcher cancels when the bound is passed.</param>
	/// <returns>The watcher, whose <see cref="IsTripped"/> tells why the script ended.</returns>
	internal static LuaMemoryWatcher Attach(LuaState state, long maxBytes, CancellationTokenSource run)
	{
		var watcher = new LuaMemoryWatcher(maxBytes, run);

		state.SetHook(new LuaFunction("memory", watcher.SampleAsync), mask: string.Empty, count: HookInterval);

		return watcher;
	}

	private ValueTask<int> SampleAsync(LuaFunctionExecutionContext context, CancellationToken cancellationToken)
	{
		// A continuation can resume on another thread, and the allocation counter belongs to the thread, so a switch restarts the interval.
		int threadId = Environment.CurrentManagedThreadId;
		long allocated = GC.GetAllocatedBytesForCurrentThread();

		if (threadId != _threadId)
		{
			_threadId = threadId;
			_allocatedBytes = allocated;
		}

		long interval = allocated - _allocatedBytes;

		_allocatedBytes = allocated;
		_bytesSinceProbe += interval;

		if (_bytesSinceProbe >= _probeStepBytes && IsHeapOverBound())
		{
			IsTripped = true;
			_run.Cancel();

			throw new OperationCanceledException(_run.Token);
		}

		return ValueTask.FromResult(context.Return());
	}

	private bool IsHeapOverBound()
	{
		_bytesSinceProbe = 0;

		return GC.GetTotalMemory(forceFullCollection: false) - _baselineBytes > _maxBytes
			&& GC.GetTotalMemory(forceFullCollection: true) - _baselineBytes > _maxBytes;
	}
}
