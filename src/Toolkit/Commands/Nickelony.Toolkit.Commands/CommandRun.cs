using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace Nickelony.Toolkit.Commands;

/// <summary>The complete input of one command run: the id of the command and its arguments as JSON.</summary>
/// <remarks>
/// The request keeps a detached
/// copy of the arguments, so the caller may dispose the document that the element came from. Two requests are equal when they print the same text;
/// the <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/CommandsGuide.md#the-text-form-and-replay">commands guide</see> owns that form.
/// </remarks>
public sealed record CommandRunRequest
{
	private readonly string? _argumentsText;

	/// <param name="commandId">The id of the command to run.</param>
	/// <param name="arguments">
	/// The arguments as a JSON value, normally an object, or <see langword="null"/> when the caller gives none. A JSON <c>null</c> and an undefined
	/// element read as none when the command binds, so a command whose every parameter has a default runs without arguments.
	/// </param>
	/// <exception cref="ArgumentException">
	/// <paramref name="commandId"/> is <see langword="null"/>, empty, or holds whitespace or a control character.
	/// </exception>
	public CommandRunRequest(string commandId, JsonElement? arguments = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(commandId);

		if (!CommandRequestText.IsValidId(commandId))
		{
			throw new ArgumentException(
				$"The command id '{commandId}' must not hold whitespace or a control character, so the request prints as one line that parses back.",
				nameof(commandId)
			);
		}

		CommandId = commandId;

		if (arguments is { ValueKind: not JsonValueKind.Undefined } given)
		{
			Arguments = given.Clone();
			_argumentsText = CommandRequestText.ToCompactJson(given);
		}
	}

	/// <summary>The id of the command to run.</summary>
	public string CommandId { get; }

	/// <summary>The arguments as a JSON value, normally an object, or <see langword="null"/> when the caller gave none.</summary>
	public JsonElement? Arguments { get; }

	/// <summary>
	/// Reads the text form of a request, which a person may have typed: the id, and after whitespace the arguments as one JSON value.
	/// </summary>
	/// <returns>
	/// <see langword="true"/> when the text is a request; otherwise, <see langword="false"/>, and <paramref name="error"/> holds a sentence
	/// that a caller can show.
	/// </returns>
	/// <remarks>
	/// The method never throws for text.
	/// The <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/CommandsGuide.md#the-text-form-and-replay">commands guide</see> lists
	/// what it refuses.
	/// </remarks>
	public static bool TryParse(string? text, [NotNullWhen(true)] out CommandRunRequest? request, [NotNullWhen(false)] out string? error)
	{
		request = null;

		if (!CommandRequestText.TryParse(text, out string? commandId, out JsonElement? arguments, out error))
			return false;

		request = new CommandRunRequest(commandId, arguments);

		return true;
	}

	/// <summary>Prints the text form of the request, the inverse of <see cref="TryParse"/>.</summary>
	/// <returns>The id alone when the request has no arguments; otherwise, the id, a space and the compact JSON of the arguments.</returns>
	public override string ToString() => _argumentsText is null ? CommandId : $"{CommandId} {_argumentsText}";

	/// <summary>Determines whether another request prints the same text.</summary>
	/// <param name="other">The request to compare with.</param>
	/// <returns><see langword="true"/> when the ids are equal and the arguments print the same; otherwise, <see langword="false"/>.</returns>
	public bool Equals(CommandRunRequest? other)
	{
		return other is not null
			&& string.Equals(CommandId, other.CommandId, StringComparison.Ordinal)
			&& string.Equals(_argumentsText, other._argumentsText, StringComparison.Ordinal);
	}

	/// <summary>Returns a hash code that agrees with <see cref="Equals(CommandRunRequest?)"/>.</summary>
	/// <returns>The hash code.</returns>
	public override int GetHashCode() => HashCode.Combine(CommandId, _argumentsText);

	/// <summary>Creates a request whose arguments are the JSON form of a record, written with the rules that the runner binds with.</summary>
	/// <typeparam name="TArguments">The arguments record of the command.</typeparam>
	/// <param name="commandId">The id of the command to run.</param>
	/// <param name="arguments">The arguments to serialize.</param>
	/// <returns>The request.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="arguments"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="commandId"/> is <see langword="null"/>, empty, or holds whitespace or a control character.
	/// </exception>
	public static CommandRunRequest Create<TArguments>(string commandId, TArguments arguments)
	{
		if (arguments is null)
			throw new ArgumentNullException(nameof(arguments));

		return new CommandRunRequest(commandId, CommandJson.ToElement(arguments));
	}
}

/// <summary>Describes how a command run ended.</summary>
/// <remarks>
/// Only <see cref="Completed"/> means the handler returned.
/// </remarks>
public enum CommandRunOutcome
{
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

/// <summary>Reports how a command run ended, with the answer of the command, the reason of a failure and any attachments.</summary>
/// <remarks>
/// Two results are equal only when they are the same instance, because a JSON element and an attachment compare by identity. A caller compares
/// <see cref="Outcome"/> and the raw text of <see cref="Value"/>, or reads the answer with <see cref="ReadValue{TValue}"/>.
/// </remarks>
public sealed class CommandRunResult
{
	/// <param name="outcome">How the run ended.</param>
	/// <param name="value">
	/// The answer of the command as JSON, serialized with the rules that bind its arguments, or <see langword="null"/> when the run did not complete
	/// or the command returns nothing. A command that returns <see langword="null"/> gives a JSON <c>null</c> value.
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
	/// The answer of the command as JSON, serialized with the rules that bind its arguments, or <see langword="null"/> when the run did not complete
	/// or the command returns nothing. A command that returns <see langword="null"/> gives a JSON <c>null</c> value.
	/// </summary>
	public JsonElement? Value { get; }

	/// <summary>The reason the run did not complete, or <see langword="null"/> when it completed.</summary>
	public string? Message { get; }

	/// <summary>
	/// The exception that failed the run, the cause given to the <see cref="CommandUnavailableException"/> of an unavailable run
	/// or to the <see cref="CommandInvalidArgumentsException"/> of an invalid one, or <see langword="null"/>.
	/// </summary>
	public Exception? Exception { get; }

	/// <summary>The binary answers the handler attached, such as a viewport capture; empty unless the run completed.</summary>
	public IReadOnlyList<CommandAttachment> Attachments { get; init; } = [];

	/// <summary>
	/// Reads the answer into a type with the rules that wrote it: camelCase names, enums as strings, and a member the type lacks is an error.
	/// </summary>
	/// <typeparam name="TValue">The type of the answer, normally the one the handler returns.</typeparam>
	/// <returns>The answer, or <see langword="default"/> when <see cref="Value"/> is <see langword="null"/> or a JSON <c>null</c>.</returns>
	/// <exception cref="JsonException">The answer does not match <typeparamref name="TValue"/>.</exception>
	/// <remarks>
	/// A default <c>Deserialize</c> reads a member that the answer lacks as its default and a name by its case, so it can return a wrong answer
	/// without failing.
	/// </remarks>
	public TValue? ReadValue<TValue>() => Value is { } value ? CommandJson.Read<TValue>(value) : default;
}
