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
/// A caller that asks for a key while its work runs joins the flight and awaits the same task, so a download that three
/// views start at once downloads once. A caller that asks after the work ended starts it again, because the gate keeps
/// no result.
/// </para>
/// <para>
/// A caller that stops waiting, because its token was canceled, leaves the flight and the work
/// goes on for the callers that remain. The work is canceled, through the token it receives, only when the last
/// caller has left, and the next caller then starts it afresh. A caller that asks with a token that is already canceled
/// starts nothing.
/// </para>
/// <para>
/// The first caller starts the work on its own thread, up to the first <see langword="await"/> of the work.
/// The work receives a token of its own, never a token of a caller, because a caller that cancels must not cancel
/// the work of the others.
/// </para>
/// </remarks>
public sealed class KeyedSingleFlightGate<TKey, TResult>
	where TKey : notnull
{
	private readonly object _sync = new();
	private readonly Dictionary<TKey, FlightState> _flights;

	/// <summary>Creates a gate with no flight.</summary>
	/// <param name="comparer">
	/// Decides which keys share a flight, or <see langword="null"/> for the default comparer of the key.
	/// </param>
	public KeyedSingleFlightGate(IEqualityComparer<TKey>? comparer = null) => _flights = new Dictionary<TKey, FlightState>(comparer);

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
	/// <param name="work">
	/// Starts the work with the token of the flight; it runs only when no flight of the key exists, and it runs
	/// at most once for a flight.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the wait of this caller.</param>
	/// <returns>The result of the work, which every caller of the flight shares.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="key"/> or <paramref name="work"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="OperationCanceledException">
	/// The token canceled the wait, or the work ended by cancellation.
	/// </exception>
	/// <remarks>
	/// An exception that the work throws reaches every caller of its flight, and the next call starts the work again.
	/// </remarks>
	public async Task<TResult> RunAsync(TKey key, Func<CancellationToken, Task<TResult>> work, CancellationToken cancellationToken = default)
	{
		if (key is null)
			throw new ArgumentNullException(nameof(key));

		ArgumentNullException.ThrowIfNull(work);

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
			_ = RunFlightAsync(key, flight, work);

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

	private async Task RunFlightAsync(TKey key, FlightState flight, Func<CancellationToken, Task<TResult>> work)
	{
		try
		{
			TResult result = await work(flight.Cancellation.Token).ConfigureAwait(false);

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
			CancelQuietly(flight.Cancellation);
	}

	private static void CancelQuietly(CancellationTokenSource source)
	{
		try
		{
			source.Cancel();
		}
		catch (ObjectDisposedException)
		{
			// The work ended first and released its source.
		}
	}

	private sealed class FlightState
	{
		internal int Waiters { get; set; }

		internal CancellationTokenSource Cancellation { get; } = new();

		internal TaskCompletionSource<TResult> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
	}
}
