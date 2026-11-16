using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Testing;

/// <summary>
/// Runs one test method on a fresh STA thread and shuts the dispatcher of that thread down before the thread ends.
/// </summary>
/// <remarks>
/// <para>
/// A window that is alive when its thread ends
/// can bring the test host down, as <see cref="TestDispatcherShutdown"/> describes, so the shutdown runs on the thread
/// after the test, its cleanup and its disposal have finished.
/// </para>
/// <para>
/// A test that leaves a window shown fails after its body has passed, with the window named, because the window belongs
/// to the test that opened it and the shutdown must not hide it.
/// </para>
/// </remarks>
internal sealed class WpfTestMethodAttribute : Microsoft.VisualStudio.TestTools.UnitTesting.STATestMethodAttribute
{
	/// <param name="inner">The attribute the runtime supplied for the test method.</param>
	[SuppressMessage(
		"Usage",
		"MSTEST0057:TestMethodAttribute derived class should add CallerFilePath and CallerLineNumber parameters to its constructor",
		Justification = "The test class attribute creates this attribute at run time and the wrapped attribute carries the source location."
	)]
	public WpfTestMethodAttribute(TestMethodAttribute inner)
		: base(inner) { }

	/// <inheritdoc/>
	protected override Task<TestResult[]> ExecuteCoreAsync(ITestMethod testMethod)
	{
		TestResult[] results;

		// The wait keeps the shutdown on the thread that owns the dispatcher, which a continuation after an await would not.
		try
		{
			results = base.ExecuteCoreAsync(testMethod).GetAwaiter().GetResult();
		}
		catch (Exception exception)
		{
			_ = TestDispatcherShutdown.ShutDownCurrentThread();
			return Task.FromException<TestResult[]>(exception);
		}

		FailLeftShownWindows(TestDispatcherShutdown.ShutDownCurrentThread(), results);

		return Task.FromResult(results);
	}

	/// <summary>Turns each passed result into a failure that names the windows when the test left any shown.</summary>
	/// <param name="leftShown">
	/// The windows that were shown on the thread after the test, as <see cref="TestDispatcherShutdown"/> lists them.
	/// </param>
	/// <param name="results">The results of the test; a result that did not pass keeps its own failure.</param>
	internal static void FailLeftShownWindows(IReadOnlyList<string> leftShown, TestResult[] results)
	{
		if (leftShown.Count == 0)
			return;

		var failure = new AssertFailedException(
			$"The test left {leftShown.Count} window(s) shown on its thread: {string.Join(", ", leftShown)}. "
				+ "Close each window in the test, for example with a using statement on the host window."
		);

		foreach (TestResult result in results.Where(result => result.Outcome == UnitTestOutcome.Passed))
		{
			result.Outcome = UnitTestOutcome.Failed;
			result.TestFailureException = failure;
		}
	}
}
