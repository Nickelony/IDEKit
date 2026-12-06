using System.Text.Json;

namespace Nickelony.Toolkit.Commands;

/// <summary>
/// Reports how a command run ended, with the answer of the command, the reason of a failure and any attachments.
/// </summary>
/// <remarks>
/// Two results are equal only when they are the same instance, because a JSON element and an attachment
/// compare by identity. A caller compares <see cref="Outcome"/> and the raw text of <see cref="Value"/>,
/// or reads the answer with <see cref="ReadValue{TValue}"/>.
/// </remarks>
public sealed class CommandRunResult
{
	/// <param name="outcome">How the run ended.</param>
	/// <param name="value">
	/// The answer of the command as JSON, serialized with the rules that bind its arguments,
	/// or <see langword="null"/> when the run did not complete or the command returns nothing. A command that returns
	/// <see langword="null"/> gives a JSON <c>null</c> value.
	/// </param>
	/// <param name="message">The reason the run did not complete, or <see langword="null"/> when it completed.</param>
	/// <param name="exception">The exception that failed the run, or <see langword="null"/> when there is none.</param>
	public CommandRunResult(CommandRunOutcome outcome, JsonElement? value = null, string? message = null, Exception? exception = null)
	{
		Outcome = outcome;
		Value = value;
		Message = message;
		Exception = exception;
	}

	/// <summary>How the run ended.</summary>
	public CommandRunOutcome Outcome { get; }

	/// <summary>
	/// The answer of the command as JSON, or <see langword="null"/> when the run did not complete or the command
	/// returns nothing.
	/// </summary>
	/// <remarks>
	/// The JSON is serialized with the rules that bind the arguments. A command that returns <see langword="null"/>
	/// gives a JSON <c>null</c>.
	/// </remarks>
	public JsonElement? Value { get; }

	/// <summary>The reason the run did not complete, or <see langword="null"/> when it completed.</summary>
	public string? Message { get; }

	/// <summary>
	/// The exception that failed the run, the cause given to the <see cref="CommandUnavailableException"/>
	/// of an unavailable run or to the <see cref="CommandInvalidArgumentsException"/>
	/// of an invalid one, or <see langword="null"/>.
	/// </summary>
	public Exception? Exception { get; }

	/// <summary>
	/// The binary answers the handler attached, such as a viewport capture; empty unless the run completed.
	/// </summary>
	public IReadOnlyList<CommandAttachment> Attachments { get; init; } = [];

	/// <summary>
	/// Reads the answer into a type with the rules that wrote it: camelCase names, enums as strings, and a member
	/// the type lacks is an error.
	/// </summary>
	/// <typeparam name="TValue">The type of the answer, normally the one the handler returns.</typeparam>
	/// <returns>
	/// The answer, or <see langword="default"/> when <see cref="Value"/> is <see langword="null"/>
	/// or a JSON <c>null</c>.
	/// </returns>
	/// <exception cref="JsonException">The answer does not match <typeparamref name="TValue"/>.</exception>
	/// <remarks>
	/// A default <c>Deserialize</c> reads a member that the answer lacks as its default and a name by its case,
	/// so it can return a wrong answer without failing.
	/// </remarks>
	public TValue? ReadValue<TValue>() => Value is { } value ? CommandJson.Read<TValue>(value) : default;
}

/// <summary>Describes how a command run ended.</summary>
/// <remarks>
/// Only <see cref="Completed"/> means the handler returned.
/// The enum can grow as a runner learns another way for a command run to end, so a host that switches over it keeps a
/// default branch.
/// </remarks>
public enum CommandRunOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>
	/// The handler returned, and <see cref="CommandRunResult.Value"/> holds its answer unless the command
	/// returns nothing.
	/// </summary>
	Completed = 1,

	/// <summary>
	/// The caller's token, or a cancel request of the <see cref="OperationTracker"/> of the runner, canceled the run before
	/// the handler started or while it ran.
	/// </summary>
	Canceled = 2,

	/// <summary>
	/// The command cannot run now, and <see cref="CommandRunResult.Message"/> says why in words the caller can act on.
	/// </summary>
	/// <remarks>
	/// The handler either did not start or asked for this outcome.
	/// </remarks>
	Unavailable = 3,

	/// <summary>The catalog holds no command with the requested id.</summary>
	NotFound = 4,

	/// <summary>
	/// The arguments are no valid JSON object for the command, and <see cref="CommandRunResult.Message"/> names
	/// the field at fault.
	/// </summary>
	/// <remarks>
	/// A handler that rejects an argument which bound throws <see cref="CommandInvalidArgumentsException"/> to end
	/// the run this way.
	/// </remarks>
	InvalidArguments = 5,

	/// <summary>The handler threw, or the run could not serialize its answer or manage its undo step.</summary>
	Failed = 6,
}
