namespace Nickelony.Toolkit.Commands;

/// <summary>Describes how a command run ended.</summary>
/// <remarks>
/// Only <see cref="Completed"/> means the handler returned.
/// </remarks>
public enum CommandRunOutcome
{
	/// <summary>No outcome was recorded; no run ends as it, and a default-constructed value does not describe a run.</summary>
	Unknown = 0,

	/// <summary>The handler returned, and <see cref="CommandRunResult.Value"/> holds its answer unless the command returns nothing.</summary>
	Completed = 1,

	/// <summary>The caller's token was canceled before the handler started or while it ran.</summary>
	Canceled = 2,

	/// <summary>
	/// The command cannot run now, and <see cref="CommandRunResult.Message"/> says why in words the caller
	/// can act on. The handler either did not start or asked for this outcome.
	/// </summary>
	Unavailable = 3,

	/// <summary>The catalog holds no command with the requested id.</summary>
	NotFound = 4,

	/// <summary>
	/// The arguments are no valid JSON object for the command, and <see cref="CommandRunResult.Message"/> names the field at fault.
	/// </summary>
	/// <remarks>
	/// A handler that rejects an argument which bound throws <see cref="CommandInvalidArgumentsException"/> to end the run this way.
	/// </remarks>
	InvalidArguments = 5,

	/// <summary>The handler threw, or the run could not serialize its answer or manage its undo step.</summary>
	Failed = 6,
}
