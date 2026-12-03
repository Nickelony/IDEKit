namespace Nickelony.Toolkit.Commands;

/// <summary>
/// Ends the run as <see cref="CommandRunOutcome.InvalidArguments"/> with a reason the caller can act on.
/// </summary>
/// <remarks>
/// A handler throws it when an argument bound but names something that does not exist, such as a room id
/// the level lacks.
/// </remarks>
public sealed class CommandInvalidArgumentsException : Exception
{
	/// <param name="reason">
	/// Which argument is wrong, in words that say what to pass, such as "Room 99 does not exist. Pass 0 to 12."
	/// </param>
	/// <exception cref="ArgumentException">
	/// <paramref name="reason"/> is <see langword="null"/>, empty or whitespace-only.
	/// </exception>
	public CommandInvalidArgumentsException(string reason)
		: base(ValidateReason(reason)) { }

	/// <param name="reason">Which argument is wrong and why, in words that say what to change.</param>
	/// <param name="innerException">
	/// The failure that showed the argument to be wrong, or <see langword="null"/> for none.
	/// </param>
	/// <exception cref="ArgumentException">
	/// <paramref name="reason"/> is <see langword="null"/>, empty or whitespace-only.
	/// </exception>
	/// <remarks>
	/// The inner exception becomes the <see cref="CommandRunResult.Exception"/> of the run, so a host that logs
	/// it keeps the cause.
	/// </remarks>
	public CommandInvalidArgumentsException(string reason, Exception? innerException)
		: base(ValidateReason(reason), innerException) { }

	private static string ValidateReason(string reason)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(reason);
		return reason;
	}
}
