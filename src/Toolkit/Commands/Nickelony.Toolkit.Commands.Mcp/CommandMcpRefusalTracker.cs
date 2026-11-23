namespace Nickelony.Toolkit.Commands.Mcp;

/// <summary>
/// Remembers which client was refused which command, for the refusal cooldown, across the sessions of one server.
/// </summary>
/// <remarks>
/// The key is the cleaned name that the client gave itself together with the command, so an agent that reconnects, or a second
/// session of the same agent, finds the hold that its earlier session started and is not asked again at once. Another client, or the
/// same client for another command, is asked.
/// </remarks>
/// <param name="duration">How long a refusal holds the question back; zero keeps no hold.</param>
/// <param name="time">The clock of the hold.</param>
internal sealed class CommandMcpRefusalTracker(TimeSpan duration, TimeProvider time)
{
	private readonly Dictionary<string, long> _refusedAt = new(StringComparer.Ordinal);
	private readonly object _sync = new();

	/// <summary>How long a refusal holds the question back.</summary>
	internal TimeSpan Duration { get; } = duration;

	/// <summary>Starts the hold of a command for a client, which replaces an earlier one.</summary>
	/// <param name="clientName">The cleaned name that the client gave itself, or an empty string.</param>
	/// <param name="commandId">The id of the command that was refused.</param>
	internal void Record(string clientName, string commandId)
	{
		if (Duration <= TimeSpan.Zero)
			return;

		lock (_sync)
			_refusedAt[KeyOf(clientName, commandId)] = time.GetTimestamp();
	}

	/// <summary>How much of the hold of a command for a client is left.</summary>
	/// <param name="clientName">The cleaned name that the client gave itself, or an empty string.</param>
	/// <param name="commandId">The id of the command.</param>
	/// <returns>The time left, or <see cref="TimeSpan.Zero"/> when the client was not refused it or the hold is over.</returns>
	internal TimeSpan GetRemaining(string clientName, string commandId)
	{
		lock (_sync)
		{
			string key = KeyOf(clientName, commandId);

			if (!_refusedAt.TryGetValue(key, out long refusedAt))
				return TimeSpan.Zero;

			TimeSpan left = Duration - time.GetElapsedTime(refusedAt);

			if (left > TimeSpan.Zero)
				return left;

			_refusedAt.Remove(key);

			return TimeSpan.Zero;
		}
	}

	// A control character separates the two names, which the cleaned client name never holds.
	private static string KeyOf(string clientName, string commandId) => $"{clientName}\u0001{commandId}";
}
