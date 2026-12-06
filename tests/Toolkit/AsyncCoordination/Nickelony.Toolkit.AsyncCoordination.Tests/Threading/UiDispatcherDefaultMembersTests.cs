namespace Nickelony.Toolkit.AsyncCoordination.Tests;

/// <summary>
/// Pins the result-returning <c>InvokeAsync</c> that every <see cref="IUiDispatcher"/> gets as a default interface member,
/// written over the void overload and its token.
/// </summary>
[TestClass]
public sealed class UiDispatcherDefaultMembersTests
{
	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	[TestMethod]
	public async Task InvokeAsyncOfT_ThroughTheInterface_ReturnsTheValueOfTheCallback()
	{
		IUiDispatcher dispatcher = new RecordingUiDispatcher();

		Assert.AreEqual(42, await dispatcher.InvokeAsync(() => 42, Token));
		Assert.AreEqual("text", await dispatcher.InvokeAsync(static () => "text", Token));
	}

	[TestMethod]
	public async Task InvokeAsyncOfT_ThroughTheInterface_RunsTheCallbackOnceThroughTheVoidOverload()
	{
		var dispatcher = new RecordingUiDispatcher();
		int calls = 0;

		int value = await ((IUiDispatcher)dispatcher).InvokeAsync(() => ++calls, Token);

		Assert.AreEqual(1, value);
		Assert.AreEqual(1, calls);
		Assert.AreEqual(1, dispatcher.InvokeAsyncCount, "The default member makes one visit of the void overload.");
	}

	[TestMethod]
	public async Task InvokeAsyncOfT_ThroughTheInterface_FaultsTheTaskWithTheExceptionOfTheCallback()
	{
		IUiDispatcher dispatcher = new RecordingUiDispatcher();

		await Assert.ThrowsExactlyAsync<FormatException>(() => dispatcher.InvokeAsync<int>(static () => throw new FormatException(), Token));
	}

	[TestMethod]
	public async Task InvokeAsyncOfT_WithATokenCanceledBeforeTheCall_SkipsTheCallbackAndCancelsTheTask()
	{
		IUiDispatcher dispatcher = new RecordingUiDispatcher();
		using var canceled = new CancellationTokenSource();

		await canceled.CancelAsync();

		int calls = 0;

		Task<int> task = dispatcher.InvokeAsync(() => ++calls, canceled.Token);

		await Assert.ThrowsAsync<TaskCanceledException>(() => task);

		Assert.IsTrue(task.IsCanceled);
		Assert.AreEqual(0, calls);
	}

	[TestMethod]
	public void InvokeAsyncOfT_ThroughTheInterface_RejectsANullCallbackAtTheCall()
	{
		IUiDispatcher dispatcher = new RecordingUiDispatcher();

		Assert.ThrowsExactly<ArgumentNullException>(() => dispatcher.InvokeAsync<int>(null!, Token));
	}

	[TestMethod]
	public async Task InvokeAsyncOfT_ThroughAnotherImplementer_UsesItsOwnVoidOverload()
	{
		using var dispatcher = new DedicatedThreadDispatcher();

		int threadOfTheCallback = await ((IUiDispatcher)dispatcher).InvokeAsync(() => Environment.CurrentManagedThreadId, Token);

		Assert.AreNotEqual(Environment.CurrentManagedThreadId, threadOfTheCallback);
	}
}
