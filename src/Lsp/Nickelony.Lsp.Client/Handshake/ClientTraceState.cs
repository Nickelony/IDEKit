using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>
/// Holds the trace level that the next <c>initialize</c> request carries, which the host can change
/// while the client runs.
/// </summary>
/// <remarks>
/// The handshake and the host both send the level, and the server keeps the one it received last.
/// <see cref="SendCurrentAsync"/> serializes the sends and reads the level inside the gate, so a level never overtakes
/// a newer one.
/// </remarks>
internal sealed class ClientTraceState
{
	private int _value;

	/// <param name="initial">The level from the options of the client.</param>
	internal ClientTraceState(TraceValue initial) => _value = (int)initial;

	/// <summary>The current level, which a restart sends to the new session.</summary>
	internal TraceValue Value
	{
		get => (TraceValue)Volatile.Read(ref _value);
		set => Volatile.Write(ref _value, (int)value);
	}

	// Orders the sends. It is not disposed, because a semaphore allocates a kernel handle only when its wait handle is requested.
	private SemaphoreSlim SendGate { get; } = new(1, 1);

	/// <summary>
	/// Sends the current level, after any send that is running, and skips it when the server already holds that level.
	/// </summary>
	/// <param name="sendAsync">Sends the level to the server.</param>
	/// <param name="heldLevel">
	/// The level the server holds, or <see langword="null"/> when the caller knows of none.
	/// </param>
	/// <param name="cancellationToken">
	/// A token that can cancel the wait for the gate and is not passed on to <paramref name="sendAsync"/>.
	/// </param>
	internal async Task SendCurrentAsync(Func<TraceValue, Task> sendAsync, TraceValue? heldLevel, CancellationToken cancellationToken)
	{
		await SendGate.WaitAsync(cancellationToken).ConfigureAwait(false);

		try
		{
			TraceValue current = Value;

			if (current != heldLevel)
				await sendAsync(current).ConfigureAwait(false);
		}
		finally
		{
			SendGate.Release();
		}
	}
}
