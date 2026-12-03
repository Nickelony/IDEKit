namespace Nickelony.Toolkit.Commands;

/// <summary>Tells the runner that the command cannot run now, with a reason the caller can act on.</summary>
/// <remarks>
/// A handler throws it when the state the command needs is missing, for example when a target
/// is omitted and nothing is selected to fill it. The run ends as <see cref="CommandRunOutcome.Unavailable"/>
/// with the message of the exception, and its <see cref="CommandRunResult.Exception"/> is the inner exception
/// of this one, or <see langword="null"/> when there is none.
/// </remarks>
public sealed class CommandUnavailableException : Exception
{
	/// <param name="reason">
	/// Why the command cannot run, in words that say what to change, such as "No rooms are selected. Pass 'rooms'."
	/// </param>
	/// <exception cref="ArgumentException">
	/// <paramref name="reason"/> is <see langword="null"/>, empty or whitespace-only.
	/// </exception>
	public CommandUnavailableException(string reason)
		: base(ValidateReason(reason)) { }

	/// <param name="reason">Why the command cannot run, in words that say what to change.</param>
	/// <param name="innerException">
	/// The failure that made the command unavailable, such as a refused write, or <see langword="null"/> for none.
	/// </param>
	/// <exception cref="ArgumentException">
	/// <paramref name="reason"/> is <see langword="null"/>, empty or whitespace-only.
	/// </exception>
	/// <remarks>
	/// The inner exception becomes the <see cref="CommandRunResult.Exception"/> of the run, so a host that logs
	/// it keeps the cause.
	/// </remarks>
	public CommandUnavailableException(string reason, Exception? innerException)
		: base(ValidateReason(reason), innerException) { }

	private static string ValidateReason(string reason)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(reason);
		return reason;
	}
}
