using System.Runtime.CompilerServices;
using Nickelony.Testing;

namespace Nickelony.Toolkit.TreeList.Testing;

/// <summary>
/// Runs a test method on the thread of a pumped synchronization context, so the code under test sees the one thread
/// a UI toolkit gives it.
/// </summary>
/// <remarks>
/// <para>
/// A test host installs no synchronization context, so a continuation that captured none resumes on a pool thread.
/// A controller that belongs to the creating thread then runs its loads and its source changes on several
/// pool threads at once, which a UI thread never does. The context of this attribute queues each such continuation
/// to the test thread, which runs it while the test awaits.
/// </para>
/// <para>
/// The test body and the code it awaits with a captured
/// context run on the thread of the attribute. Work that opts out of the context, such as a <see langword="await"/>
/// with <c>ConfigureAwait(false)</c> or <see cref="Task.Run(Action)"/>, still runs on the pool,
/// as it does under a toolkit.
/// </para>
/// </remarks>
internal sealed class OwnerThreadTestMethodAttribute : TestMethodAttribute
{
	// A test that never ends is cut by the session timeout of the runsettings, so this bound only keeps the pump from outliving it.
	private static readonly TimeSpan s_limit = TimeSpan.FromMinutes(10);

	private readonly TestMethodAttribute _inner;

	/// <param name="inner">The attribute the runtime supplied for the test method.</param>
	public OwnerThreadTestMethodAttribute(
		TestMethodAttribute inner,
		[CallerFilePath] string callerFilePath = "",
		[CallerLineNumber] int callerLineNumber = -1
	)
		: base(callerFilePath, callerLineNumber)
	{
		_inner = inner;
	}

	/// <inheritdoc/>
	public override Task<TestResult[]> ExecuteAsync(ITestMethod testMethod)
	{
		using var owner = new FakePumpedUiThread(installSynchronizationContext: true);

		Task<TestResult[]> run = _inner.ExecuteAsync(testMethod);

		owner.PumpUntil(() => run.IsCompleted, s_limit);

		return run;
	}
}
