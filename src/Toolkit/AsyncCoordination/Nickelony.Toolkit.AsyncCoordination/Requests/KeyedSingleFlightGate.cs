using Nickelony.Toolkit.AsyncCoordination.Callbacks;

namespace Nickelony.Toolkit.AsyncCoordination.Requests;

/// <summary>
/// Runs the work of a key once however many callers ask for it at the same time, and hands every caller the one result.
/// </summary>
/// <typeparam name="TKey">
/// The key that identifies the work. The comparer given to the gate decides which keys share a flight.
/// </typeparam>
/// <typeparam name="TResult">The result of the work.</typeparam>
/// <remarks>
/// <para>
/// A caller that asks for a key while its work runs joins the flight and awaits the same task, so three views
/// that start one download share it. A caller that asks after the work ended starts it again, because the gate keeps
/// no result.
/// </para>
/// <para>
/// A caller whose token is canceled leaves the flight, and the work goes on for the callers that remain.
/// The work is canceled, through the token it receives, only when the last caller has left, and the next caller
/// starts it afresh. A caller that asks with a canceled token starts nothing.
/// </para>
/// <para>
/// The first caller starts the work on its own thread, up to the first <see langword="await"/> of the work.
/// The work receives a token of its own, never a caller's, so no caller cancels the work of the others.
/// </para>
/// </remarks>
public sealed class KeyedSingleFlightGate<TKey, TResult>
	where TKey : notnull
{
	private readonly object _sync = new();
	private readonly Dictionary<TKey, FlightState> _flights;
	private readonly Action<Exception> _reportFault;

	/// <summary>Creates a gate with no flight.</summary>
	/// <param name="comparer">
	/// Decides which keys share a flight, or <see langword="null"/> for the default comparer of the key.
	/// </param>
	/// <param name="reportFault">
	/// Receives the exception of a cancellation callback that threw when the last caller left and the gate canceled the work,
	/// on the thread that canceled it, or <see langword="null"/> to drop it; an exception that the action throws propagates.
	/// </param>
	public KeyedSingleFlightGate(IEqualityComparer<TKey>? comparer = null, Action<Exception>? reportFault = null)
	{
		_flights = new Dictionary<TKey, FlightState>(comparer);
		_reportFault = reportFault ?? DropFault;
	}

	/// <summary>Tells whether the work of a key is running.</summary>
	/// <param name="key">The key.</param>
	/// <returns><see langword="true"/> while a flight of the key has a caller waiting.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
	public bool IsRunning(TKey key)
	{
		if (key is null)
			throw new ArgumentNullException(nameof(key));

		lock (_sync)
			return _flights.ContainsKey(key);
	}

	/// <summary>Runs the work of a key, or joins the flight that runs it.</summary>
	/// <param name="key">The key of the work.</param>
	/// <param name="workAsync">
	/// Starts the work with the token of the flight; it runs only when no flight of the key exists, and it runs
	/// at most once for a flight.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the wait of this caller.</param>
	/// <returns>The result of the work, which every caller of the flight shares.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="key"/> or <paramref name="workAsync"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="OperationCanceledException">
	/// The token canceled the wait, or the work ended by cancellation.
	/// </exception>
	/// <remarks>
	/// An exception that the work throws reaches every caller of its flight, and the next call starts the work again.
	/// </remarks>
	public async Task<TResult> RunAsync(TKey key, Func<CancellationToken, Task<TResult>> workAsync, CancellationToken cancellationToken = default)
	{
		if (key is null)
			throw new ArgumentNullException(nameof(key));

		ArgumentNullException.ThrowIfNull(workAsync);

		cancellationToken.ThrowIfCancellationRequested();

		FlightState flight;
		bool starts;

		lock (_sync)
		{
			starts = !_flights.TryGetValue(key, out FlightState? existing);
			flight = existing ?? new FlightState();

			if (starts)
				_flights[key] = flight;

			flight.Waiters++;
		}

		if (starts)
			_ = RunFlightAsync(key, flight, workAsync);

		try
		{
			return await flight.Result.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			Leave(key, flight);
			throw;
		}
	}

	private async Task RunFlightAsync(TKey key, FlightState flight, Func<CancellationToken, Task<TResult>> workAsync)
	{
		try
		{
			TResult result = await workAsync(flight.Cancellation.Token).ConfigureAwait(false);

			End(key, flight);
			flight.Result.TrySetResult(result);
		}
		catch (OperationCanceledException exception)
		{
			End(key, flight);
			flight.Result.TrySetCanceled(exception.CancellationToken);
		}
		catch (Exception exception)
		{
			End(key, flight);
			flight.Result.TrySetException(exception);
		}
		finally
		{
			flight.Cancellation.Dispose();
		}
	}

	// The flight ends before its result is published, so a caller that sees the result and asks again starts the work afresh.
	private void End(TKey key, FlightState flight)
	{
		lock (_sync)
		{
			if (_flights.TryGetValue(key, out FlightState? current) && ReferenceEquals(current, flight))
				_flights.Remove(key);
		}
	}

	private void Leave(TKey key, FlightState flight)
	{
		bool isLast;

		lock (_sync)
		{
			isLast = --flight.Waiters == 0;

			if (isLast && _flights.TryGetValue(key, out FlightState? current) && ReferenceEquals(current, flight))
				_flights.Remove(key);
		}

		// The work is canceled outside the lock, because its cancellation callbacks are the work's own.
		if (isLast)
			CallbackContainment.TryCancel(flight.Cancellation, _reportFault);
	}

	private static void DropFault(Exception exception)
	{
		// The gate was given no receiver for the fault of a cancellation callback, which belongs to the work and not to the caller
		// that left.
	}

	private sealed class FlightState
	{
		internal int Waiters { get; set; }

		internal CancellationTokenSource Cancellation { get; } = new();

		internal TaskCompletionSource<TResult> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
	}
}
