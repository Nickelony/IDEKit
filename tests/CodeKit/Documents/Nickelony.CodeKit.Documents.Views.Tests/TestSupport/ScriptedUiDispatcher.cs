using Nickelony.Toolkit.AsyncCoordination.Threading;

namespace Nickelony.CodeKit.Documents.Views.Tests;

/// <summary>
/// A dispatcher whose <see cref="InvokeAsync"/> and <see cref="Post"/> play back delegates the test supplies;
/// the coordinator reaches no other member but <see cref="CheckAccess"/>.
/// </summary>
/// <remarks>
/// Without a post delegate, <see cref="Post"/> throws, which the coordinator
/// treats as a rejected post. It stays apart from <c>FakePumpedDispatcher</c> because the coordinator tests
/// need to choose when an invocation completes, whether it faults or never returns, and whether a post is rejected.
/// <see cref="CheckAccess"/> answers <see langword="true"/> unless the test says otherwise, because the script runs an
/// action on whatever thread the test chose, so a view that carries a scripted dispatcher is called where the
/// coordinator's step runs.
/// Every other member throws, so a test proves the coordinator reaches nothing else.
/// </remarks>
internal sealed class ScriptedUiDispatcher(Func<Action, Task> invokeAsync, Action<Action>? post = null) : IUiDispatcher
{
	public Task InvokeAsync(Action callback, CancellationToken cancellationToken = default) => invokeAsync(callback);

	/// <summary>Whether <see cref="CheckAccess"/> answers that the caller is on the thread of the dispatcher.</summary>
	internal bool HasAccess { get; set; } = true;

	public bool CheckAccess() => HasAccess;

	public void VerifyAccess() => throw new NotSupportedException();

	public void Invoke(Action callback) => throw new NotSupportedException();

	public TResult Invoke<TResult>(Func<TResult> callback) => throw new NotSupportedException();

	public void Post(Action callback, UiDispatcherPriority priority = UiDispatcherPriority.Normal) =>
		(post ?? throw new NotSupportedException()).Invoke(callback);

	public IDisposable Schedule(TimeSpan delay, Action callback) => throw new NotSupportedException();
}
