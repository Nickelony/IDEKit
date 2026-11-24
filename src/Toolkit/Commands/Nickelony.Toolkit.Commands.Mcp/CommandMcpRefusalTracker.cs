namespace Nickelony.Toolkit.Commands.Mcp;

/// <summary>
/// Remembers which client was refused which command, for the refusal cooldown, across the sessions of one server.
/// </summary>
/// <remarks>
/// The key is the pair of the cleaned name that the client gave itself and the command, so an agent that reconnects, or a second
/// session of the same agent, finds the hold that its earlier session started and is not asked again at once. Another client, or the
/// same client for another command, is asked.
/// </remarks>
/// <param name="duration">How long a refusal holds the question back; zero keeps no hold.</param>
/// <param name="time">The clock of the hold.</param>
internal sealed class CommandMcpRefusalTracker(TimeSpan duration, TimeProvider time)
{
	private readonly Dictionary<(string ClientName, string CommandId), long> _refusedAt = new();
	private readonly object _sync = new();

	/// <summary>How long a refusal holds the question back.</summary>
	internal TimeSpan Duration { get; } = duration;

	/// <summary>How many holds the tracker keeps, the ones that are over and were not asked for yet included.</summary>
	internal int Count
	{
		get
		{
			lock (_sync)
				return _refusedAt.Count;
		}
	}

	/// <summary>Starts the hold of a command for a client, which replaces an earlier one.</summary>
	/// <param name="clientName">The cleaned name that the client gave itself, or an empty string.</param>
	/// <param name="commandId">The id of the command that was refused.</param>
	internal void Record(string clientName, string commandId)
	{
		if (Duration <= TimeSpan.Zero)
			return;

		lock (_sync)
		{
			// The table lives as long as the server, so the holds that are over leave it here and not only when the same client asks again.
			foreach ((string ClientName, string CommandId) expired in _refusedAt.Where(entry => IsOver(entry.Value)).Select(entry => entry.Key).ToList())
				_refusedAt.Remove(expired);

			_refusedAt[(clientName, commandId)] = time.GetTimestamp();
		}
	}

	/// <summary>How much of the hold of a command for a client is left.</summary>
	/// <param name="clientName">The cleaned name that the client gave itself, or an empty string.</param>
	/// <param name="commandId">The id of the command.</param>
	/// <returns>The time left, or <see cref="TimeSpan.Zero"/> when the client was not refused it or the hold is over.</returns>
	internal TimeSpan GetRemaining(string clientName, string commandId)
	{
		lock (_sync)
		{
			(string, string) key = (clientName, commandId);

			if (!_refusedAt.TryGetValue(key, out long refusedAt))
				return TimeSpan.Zero;

			TimeSpan left = Duration - time.GetElapsedTime(refusedAt);

			if (left > TimeSpan.Zero)
				return left;

			_refusedAt.Remove(key);

			return TimeSpan.Zero;
		}
	}

	private bool IsOver(long refusedAt) => Duration - time.GetElapsedTime(refusedAt) <= TimeSpan.Zero;
}
