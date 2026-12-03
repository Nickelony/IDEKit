namespace Nickelony.Toolkit.AsyncCoordination.Tests;

/// <summary>
/// Pins the callback containment: a throwing callback is reported and reported as not applied, the helper contains
/// every exception including a cancellation, a fallback value replaces the result of a callback that threw,
/// and the cancellation of a source reports the callbacks that threw without ending the cancellation.
/// </summary>
[TestClass]
public sealed class CallbackContainmentTests
{
	[TestMethod]
	public void TryRun_CompletingCallback_ReturnsTrueAndReportsNothing()
	{
		bool invoked = false;
		bool reported = false;

		bool applied = CallbackContainment.TryRun(() => invoked = true, _ => reported = true);

		Assert.IsTrue(applied);
		Assert.IsTrue(invoked);
		Assert.IsFalse(reported);
	}

	[TestMethod]
	public void TryRun_ThrowingCallback_ReportsTheFaultAndReturnsFalse()
	{
		var failure = new InvalidOperationException("host failure");
		Exception? reported = null;

		bool applied = CallbackContainment.TryRun(() => throw failure, exception => reported = exception);

		Assert.IsFalse(applied);
		Assert.AreSame(failure, reported);
	}

	[TestMethod]
	public void TryRun_ThrowingCallbackWithACancellation_IsContained()
	{
		Exception? reported = null;

		// A host callback is synchronous user code with no cancellation contract, so a cancellation it
		// throws must be contained like any other host failure.
		bool applied = CallbackContainment.TryRun(() => throw new OperationCanceledException(), exception => reported = exception);

		Assert.IsFalse(applied);
		Assert.IsInstanceOfType<OperationCanceledException>(reported);
	}

	[TestMethod]
	public void TryRun_Result_CompletingCallback_ReturnsTheResult()
	{
		bool applied = CallbackContainment.TryRun(() => 42, static _ => { }, out int result);

		Assert.IsTrue(applied);
		Assert.AreEqual(42, result);
	}

	[TestMethod]
	public void TryRun_Result_ThrowingCallback_ReturnsFalseWithTheDefaultResult()
	{
		var failure = new InvalidOperationException("host failure");
		Exception? reported = null;

		bool applied = CallbackContainment.TryRun<int>(() => throw failure, exception => reported = exception, out int result);

		Assert.IsFalse(applied);
		Assert.AreEqual(0, result);
		Assert.AreSame(failure, reported);
	}

	[TestMethod]
	public void RunOrDefault_CompletingCallback_ReturnsItsResultAndReportsNothing()
	{
		bool reported = false;

		int result = CallbackContainment.RunOrDefault(() => 7, fallbackValue: 42, _ => reported = true);

		Assert.AreEqual(7, result);
		Assert.IsFalse(reported);
	}

	[TestMethod]
	public void RunOrDefault_ThrowingCallback_ReportsTheFaultAndReturnsTheFallbackValue()
	{
		var failure = new InvalidOperationException("Simulated hook failure.");
		Exception? reported = null;

		int result = CallbackContainment.RunOrDefault<int>(() => throw failure, fallbackValue: 42, exception => reported = exception);

		Assert.AreEqual(42, result);
		Assert.AreSame(failure, reported);
	}

	[TestMethod]
	public void RunOrDefault_WhenReportingTheFaultThrows_PropagatesTheReportingFailure()
	{
		var reportingFailure = new InvalidOperationException("reporting failure");

		InvalidOperationException thrown = Assert.ThrowsExactly<InvalidOperationException>(() =>
			CallbackContainment.RunOrDefault<int>(() => throw new IOException(), fallbackValue: 0, _ => throw reportingFailure)
		);

		Assert.AreSame(reportingFailure, thrown);
	}

	[TestMethod]
	public void TryCancel_CancelsTheSourceAndReportsNothing()
	{
		using var source = new CancellationTokenSource();
		bool reported = false;

		bool canceled = CallbackContainment.TryCancel(source, _ => reported = true);

		Assert.IsTrue(canceled);
		Assert.IsTrue(source.IsCancellationRequested);
		Assert.IsFalse(reported);
	}

	[TestMethod]
	public void TryCancel_ThrowingCallback_ReportsItCancelsAndStillRunsTheOtherCallbacks()
	{
		using var source = new CancellationTokenSource();

		var failure = new InvalidOperationException("host failure");

		Exception? reported = null;
		bool otherCallbackRan = false;

		using CancellationTokenRegistration throwing = source.Token.Register(() => throw failure);
		using CancellationTokenRegistration other = source.Token.Register(() => otherCallbackRan = true);

		bool canceled = CallbackContainment.TryCancel(source, exception => reported = exception);

		Assert.IsTrue(canceled);
		Assert.IsTrue(source.IsCancellationRequested);
		Assert.IsTrue(otherCallbackRan);

		AggregateException aggregate = Assert.IsInstanceOfType<AggregateException>(reported);

		Assert.AreSame(failure, aggregate.InnerExceptions.Single());
	}

	[TestMethod]
	public void TryCancel_DisposedSource_ReturnsFalseAndReportsNothing()
	{
		var source = new CancellationTokenSource();
		bool reported = false;

		source.Dispose();

		bool canceled = CallbackContainment.TryCancel(source, _ => reported = true);

		Assert.IsFalse(canceled);
		Assert.IsFalse(reported);
	}

	[TestMethod]
	public void TryCancel_CanceledSource_ReturnsTrueAndRunsNoCallbackAgain()
	{
		using var source = new CancellationTokenSource();
		int runs = 0;

		using CancellationTokenRegistration registration = source.Token.Register(() => runs++);

		CallbackContainment.TryCancel(source, static _ => { });

		bool canceled = CallbackContainment.TryCancel(source, static _ => { });

		Assert.IsTrue(canceled);
		Assert.AreEqual(1, runs);
	}

	[TestMethod]
	public void TryCancel_WhenReportingTheFaultThrows_PropagatesTheReportingFailure()
	{
		using var source = new CancellationTokenSource();
		var reportingFailure = new InvalidOperationException("reporting failure");

		using CancellationTokenRegistration registration = source.Token.Register(() => throw new IOException());

		InvalidOperationException thrown = Assert.ThrowsExactly<InvalidOperationException>(() =>
			CallbackContainment.TryCancel(source, _ => throw reportingFailure)
		);

		Assert.AreSame(reportingFailure, thrown);
		Assert.IsTrue(source.IsCancellationRequested);
	}

	[TestMethod]
	public void Members_GivenNull_ThrowArgumentNullException()
	{
		using var source = new CancellationTokenSource();

		Assert.ThrowsExactly<ArgumentNullException>(() => CallbackContainment.TryRun(null!, static _ => { }));
		Assert.ThrowsExactly<ArgumentNullException>(() => CallbackContainment.TryRun(static () => { }, null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => CallbackContainment.TryRun<int>(null!, static _ => { }, out _));
		Assert.ThrowsExactly<ArgumentNullException>(() => CallbackContainment.TryRun(static () => 1, null!, out int _));
		Assert.ThrowsExactly<ArgumentNullException>(() => CallbackContainment.RunOrDefault<int>(null!, fallbackValue: 0, static _ => { }));
		Assert.ThrowsExactly<ArgumentNullException>(() => CallbackContainment.RunOrDefault(static () => 1, fallbackValue: 0, null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => CallbackContainment.TryCancel(null!, static _ => { }));
		Assert.ThrowsExactly<ArgumentNullException>(() => CallbackContainment.TryCancel(source, null!));
	}
}
