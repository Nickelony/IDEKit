using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Toolkit.AsyncCoordination.Threading;

/// <summary>
/// A UI-framework-neutral dispatcher: the interface that code uses to marshal work onto the UI thread
/// without referencing the dispatcher type of a UI framework.
/// </summary>
/// <remarks>
/// The WPF and Avalonia adapter packages wrap the dispatcher of their toolkit,
/// so a consumer can configure a component with one dispatcher value; a host that runs its UI on its own scheduler
/// can implement this interface over that scheduler. Queued work runs in the execution context of its caller, as in the
/// dispatchers of the toolkit, because an undo history tells from it whose change it is.
/// <see cref="Invoke"/> and <see cref="InvokeAsync"/> run
/// inline when already on the dispatcher thread and marshal otherwise; <see cref="Post"/> and <see cref="Schedule"/>
/// never block the caller. A dispatcher that has shut
/// down never runs a marshaled call, and <see cref="Invoke"/> then throws <see cref="OperationCanceledException"/>
/// instead of returning as if the callback had run. Another member of a dispatcher that is shutting down may reject
/// a call with an <see cref="OperationCanceledException"/> or an <see cref="InvalidOperationException"/>;
/// the components that take a dispatcher treat either as the end of the work. Members added after 1.0 arrive only as
/// default interface members, and <see cref="InvokeAsync{TResult}"/> is the first such member, so an implementation or a
/// decorator that forwards the members it knows keeps compiling.
/// </remarks>
[SuppressMessage(
	"ApiDesign",
	"RS0026:Do not add multiple public overloads with optional parameters",
	Justification = "A call binds by the shape of its callback, and the default member reaches the void overload through a block-bodied lambda, so neither overload calls itself."
)]
public interface IUiDispatcher
{
	/// <summary>Whether the calling thread is the dispatcher thread.</summary>
	bool CheckAccess();

	/// <summary>Verifies that the calling thread is the dispatcher thread.</summary>
	/// <exception cref="InvalidOperationException">The calling thread is not the dispatcher thread.</exception>
	void VerifyAccess();

	/// <summary>
	/// Runs <paramref name="callback"/> on the dispatcher thread, blocking the caller until it returns.
	/// </summary>
	/// <exception cref="ArgumentNullException"><paramref name="callback"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">
	/// The dispatcher has shut down, so the callback never ran.
	/// </exception>
	void Invoke(Action callback);

	/// <summary>
	/// Runs <paramref name="callback"/> on the dispatcher thread, blocking the caller until it returns,
	/// and returns its result.
	/// </summary>
	/// <typeparam name="TResult">The callback's result type.</typeparam>
	/// <param name="callback">The callback to run.</param>
	/// <returns>The value returned by <paramref name="callback"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="callback"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">
	/// The dispatcher has shut down, so the callback never ran.
	/// </exception>
	TResult Invoke<TResult>(Func<TResult> callback);

	/// <summary>
	/// Runs <paramref name="callback"/> on the dispatcher thread without blocking the caller when the caller
	/// is not already on the dispatcher thread.
	/// </summary>
	/// <param name="callback">The callback to run.</param>
	/// <param name="cancellationToken">A token that can cancel the call before the callback runs.</param>
	/// <returns>
	/// A task that completes after the callback has run on the dispatcher, and is canceled when the token was canceled
	/// before the callback ran.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="callback"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A token that is canceled before the callback runs skips it and cancels the task, which then ends with
	/// <see cref="OperationCanceledException"/> in an <see langword="await"/>, whether the call ran inline on the dispatcher
	/// thread or queued. A callback that already started runs to its end, and the token does not interrupt it. The
	/// returned task carries no result; <see cref="InvokeAsync{TResult}"/> returns one.
	/// </remarks>
	Task InvokeAsync(Action callback, CancellationToken cancellationToken = default);

	/// <summary>
	/// Runs <paramref name="callback"/> on the dispatcher thread without blocking the caller when the caller
	/// is not already on the dispatcher thread, and returns its result.
	/// </summary>
	/// <typeparam name="TResult">The callback's result type.</typeparam>
	/// <param name="callback">The callback to run.</param>
	/// <param name="cancellationToken">A token that can cancel the call before the callback runs.</param>
	/// <returns>
	/// A task that completes with the value of the callback after it ran on the dispatcher, and is canceled when the token
	/// was canceled before the callback ran.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="callback"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The default member runs <paramref name="callback"/> through <see cref="InvokeAsync(Action, CancellationToken)"/>, so an
	/// implementation that cannot do better needs no code for it. The WPF and Avalonia adapters override it with the
	/// result-returning call of their framework.
	/// </remarks>
	Task<TResult> InvokeAsync<TResult>(Func<TResult> callback, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(callback);

		return ReadResultAsync(this, callback, cancellationToken);
	}

	/// <summary>Queues <paramref name="callback"/> to run on the dispatcher thread without waiting for it.</summary>
	/// <param name="callback">The callback to run.</param>
	/// <param name="priority">The priority the callback is queued at.</param>
	/// <exception cref="ArgumentNullException"><paramref name="callback"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A callback that throws is not contained: the exception reaches
	/// the unhandled-exception path of the dispatcher, such as the <c>UnhandledException</c> event of a WPF dispatcher,
	/// and the caller never sees it. A callback that must not take the dispatcher thread down runs its work
	/// through <c>CallbackContainment</c>.
	/// </remarks>
	void Post(Action callback, UiDispatcherPriority priority = UiDispatcherPriority.Normal);

	/// <summary>
	/// Schedules <paramref name="callback"/> to run once on the dispatcher thread after <paramref name="delay"/>.
	/// </summary>
	/// <param name="delay">The delay before the callback runs.</param>
	/// <param name="callback">The callback to run.</param>
	/// <returns>A handle that cancels the scheduled callback when disposed before it runs.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="callback"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="delay"/> is negative.</exception>
	/// <remarks>
	/// Arming a new schedule does not cancel a previous one, so a caller that wants replacement semantics disposes
	/// the previous handle first; the returned handle is a no-op once the callback has run. A callback that throws
	/// reaches the unhandled-exception path of the dispatcher, as for <see cref="Post"/>.
	/// </remarks>
	IDisposable Schedule(TimeSpan delay, Action callback);

	// The value reaches the task through a one-element array, because the callback of the void overload cannot return it, and an array needs no
	// default value for an unconstrained result type. The lambda has a block body: an expression body that assigns would bind to the
	// result-returning overload and call this member again.
	private static async Task<TResult> ReadResultAsync<TResult>(IUiDispatcher dispatcher, Func<TResult> callback, CancellationToken cancellationToken)
	{
		TResult[] result = new TResult[1];

		await dispatcher
			.InvokeAsync(
				() =>
				{
					result[0] = callback();
				},

				cancellationToken
			)
			.ConfigureAwait(false);

		return result[0];
	}
}
