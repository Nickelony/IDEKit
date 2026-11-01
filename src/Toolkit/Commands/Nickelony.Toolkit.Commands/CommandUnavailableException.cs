namespace Nickelony.Toolkit.Commands;

/// <summary>Tells the runner that the command cannot run now, with a reason the caller can act on.</summary>
/// <remarks>
/// A handler throws it when the state the command needs is missing, for example when a target is omitted and nothing is selected to fill it.
/// The run ends as <see cref="CommandRunOutcome.Unavailable"/> with the message of the exception, and the run reports no exception.
/// </remarks>
public sealed class CommandUnavailableException : Exception
{
	/// <param name="reason">Why the command cannot run, in words that say what to change, such as "No rooms are selected. Pass 'rooms'."</param>
	/// <exception cref="ArgumentException"><paramref name="reason"/> is <see langword="null"/>, empty or whitespace-only.</exception>
	public CommandUnavailableException(string reason)
		: base(RequireReason(reason)) { }

	private static string RequireReason(string reason)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(reason);

		return reason;
	}
}
