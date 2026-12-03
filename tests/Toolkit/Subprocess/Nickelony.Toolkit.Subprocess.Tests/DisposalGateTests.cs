using System.ComponentModel;

namespace Nickelony.Toolkit.Subprocess.Tests;

/// <summary>Verifies the claim-once disposal and the failure translation of <see cref="DisposalGate"/>.</summary>
[TestClass]
public sealed class DisposalGateTests
{
	[TestMethod]
	public void Execute_NotDisposed_RunsTheOperation()
	{
		var guard = new DisposalGate();
		Assert.AreEqual(42, guard.Run(new object(), () => 42));
	}

	[TestMethod]
	public void Execute_NotDisposed_PropagatesTheFailure()
	{
		var guard = new DisposalGate();
		Assert.ThrowsExactly<InvalidOperationException>(() => guard.Run<int>(new object(), () => throw new InvalidOperationException()));
	}

	[TestMethod]
	public void Execute_Disposed_ThrowsObjectDisposedException()
	{
		var guard = new DisposalGate();
		object instance = new();
		guard.TryBeginDispose();

		Assert.ThrowsExactly<ObjectDisposedException>(() => guard.Run(instance, () => 42));
		Assert.ThrowsExactly<ObjectDisposedException>(() => guard.Run(instance, static () => { }));
		Assert.ThrowsExactly<ObjectDisposedException>(() => guard.ThrowIfDisposed(instance));
	}

	[TestMethod]
	public void Execute_DisposalDuringOperation_TranslatesTheFailure()
	{
		var guard = new DisposalGate();

		// The operation claims disposal and then fails the way the inner adapter would; the guard must report
		// the documented ObjectDisposedException instead of the inner failure.
		Assert.ThrowsExactly<ObjectDisposedException>(() =>
			guard.Run(
				new object(),

				() =>
				{
					guard.TryBeginDispose();
					throw new InvalidOperationException("inner failure");
				}
			)
		);
	}

	[TestMethod]
	public void Execute_DisposalDuringOperation_KeepsAnInnerDisposedException()
	{
		var guard = new DisposalGate();

		ObjectDisposedException exception = Assert.ThrowsExactly<ObjectDisposedException>(() =>
			guard.Run<int>(
				new object(),

				() =>
				{
					guard.TryBeginDispose();
					throw new ObjectDisposedException("inner");
				}
			)
		);

		Assert.AreEqual("inner", exception.ObjectName);
	}

	[TestMethod]
	public void Execute_DisposalDuringOperation_KeepsANonDisposalFailure()
	{
		// A racing failure that is not the released resource's own reaction keeps its type, so disposal never
		// masks a genuine fault: a racing Kill's Win32Exception, a read fault, or a caller's cancellation.
		Assert.ThrowsExactly<Win32Exception>(() => Race(new Win32Exception(5)));
		Assert.ThrowsExactly<IOException>(() => Race(new IOException("The racing write failed.")));
		Assert.ThrowsExactly<OperationCanceledException>(() => Race(new OperationCanceledException()));

		static void Race(Exception planned)
		{
			// Each case claims disposal on its own guard: a guard that is already disposed rejects the call
			// before the operation runs, which is a different path from the racing one under test.
			var guard = new DisposalGate();

			_ = guard.Run<int>(
				new object(),

				() =>
				{
					guard.TryBeginDispose();
					throw planned;
				}
			);
		}
	}

	[TestMethod]
	public void ExecuteUnmasked_NotDisposed_RunsTheOperation()
	{
		var guard = new DisposalGate();
		Assert.AreEqual(42, guard.RunUnmasked(new object(), () => 42));
	}

	[TestMethod]
	public void ExecuteUnmasked_Disposed_ThrowsObjectDisposedException()
	{
		var guard = new DisposalGate();
		object instance = new();
		guard.TryBeginDispose();

		Assert.ThrowsExactly<ObjectDisposedException>(() => guard.RunUnmasked(instance, () => 42));
	}

	[TestMethod]
	public void ExecuteUnmasked_DisposalDuringOperation_KeepsTheGenuineFailure()
	{
		var guard = new DisposalGate();

		// A member whose own failure is meaningful before disposal - an exit code read before the process
		// exited - must not have that failure reported as the disposal result.
		InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(() =>
			guard.RunUnmasked<int>(
				new object(),

				() =>
				{
					guard.TryBeginDispose();
					throw new InvalidOperationException("The process has not exited.");
				}
			)
		);

		Assert.AreEqual("The process has not exited.", exception.Message);
	}

	[TestMethod]
	public void TryBeginDispose_IsClaimedOnce()
	{
		var guard = new DisposalGate();

		Assert.IsFalse(guard.IsDisposed);
		Assert.IsTrue(guard.TryBeginDispose());
		Assert.IsTrue(guard.IsDisposed);
		Assert.IsFalse(guard.TryBeginDispose());
	}
}
