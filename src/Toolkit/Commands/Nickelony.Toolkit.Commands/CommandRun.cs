using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace Nickelony.Toolkit.Commands;

/// <summary>The complete input of one command run: the id of the command and its arguments as JSON.</summary>
/// <remarks>
/// <para>
/// The request keeps a detached copy of the arguments, so the caller may dispose the document that the element came from.
/// </para>
/// <para>
/// <see cref="ToString"/> prints the text form, and <see cref="TryParse"/> reads it back. The text is the id alone when there are no arguments, and
/// otherwise the id, a space and the arguments as one compact JSON value, such as <c>rooms.rotate {"quarterTurns":-1,"rooms":[12,13]}</c>. It is
/// one line: the id holds no whitespace, and the JSON escapes every control and non-ASCII character, so a printed request holds no line break
/// and no character beyond ASCII. Equality compares the id and that compact JSON text, so two requests are equal when they print the same.
/// </para>
/// </remarks>
public sealed record CommandRunRequest
{
	private readonly string? _argumentsText;

	/// <param name="commandId">The id of the command to run.</param>
	/// <param name="arguments">
	/// The arguments as a JSON value, normally an object, or <see langword="null"/> when the caller gives none. A JSON <c>null</c> and an
	/// undefined element read as none when the command binds, so a command whose every parameter has a default runs without arguments.
	/// </param>
	/// <exception cref="ArgumentException"><paramref name="commandId"/> is <see langword="null"/>, empty or holds whitespace.</exception>
	public CommandRunRequest(string commandId, JsonElement? arguments = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(commandId);

		if (commandId.Any(char.IsWhiteSpace))
			throw new ArgumentException($"The command id '{commandId}' must not hold whitespace, so the request prints as one line that parses back.", nameof(commandId));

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

	/// <summary>Reads the text form of a request, which a person may have typed.</summary>
	/// <param name="text">
	/// The id, and after any whitespace the arguments as one JSON value. The text may carry whitespace around it and between its two parts, and it may
	/// not hold a line break.
	/// </param>
	/// <param name="request">The request when the method returns <see langword="true"/>; otherwise, <see langword="null"/>.</param>
	/// <param name="error">
	/// When the method returns <see langword="false"/>, a sentence that says what is wrong with the text and that a caller can show; otherwise,
	/// <see langword="null"/>.
	/// </param>
	/// <returns><see langword="true"/> when the text is a request; otherwise, <see langword="false"/>.</returns>
	/// <remarks>
	/// The method fails for text that no request prints as: an empty text, a second line, arguments that are not one valid JSON value, and
	/// anything after that value. It accepts any JSON value as the arguments, because the runner reports arguments that are no object.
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
	public bool Equals(CommandRunRequest? other) =>
		other is not null
		&& string.Equals(CommandId, other.CommandId, StringComparison.Ordinal)
		&& string.Equals(_argumentsText, other._argumentsText, StringComparison.Ordinal);

	/// <summary>Returns a hash code that agrees with <see cref="Equals(CommandRunRequest?)"/>.</summary>
	/// <returns>The hash code.</returns>
	public override int GetHashCode() => HashCode.Combine(CommandId, _argumentsText);

	/// <summary>Creates a request whose arguments are the JSON form of a record, written with the rules that the runner binds with.</summary>
	/// <typeparam name="TArguments">The arguments record of the command.</typeparam>
	/// <param name="commandId">The id of the command to run.</param>
	/// <param name="arguments">The arguments to serialize.</param>
	/// <returns>The request.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="arguments"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="commandId"/> is <see langword="null"/>, empty or holds whitespace.</exception>
	public static CommandRunRequest Create<TArguments>(string commandId, TArguments arguments)
	{
		if (arguments is null)
			throw new ArgumentNullException(nameof(arguments));

		return new CommandRunRequest(commandId, CommandJson.ToElement(arguments));
	}
}

/// <summary>Describes how a command run ended.</summary>
/// <remarks>
/// The set can grow, so a <see langword="switch"/> over it keeps a default branch. Only <see cref="Completed"/> means the handler returned.
/// </remarks>
public enum CommandRunOutcome
{
	/// <summary>The handler returned, and <see cref="CommandRunResult.Value"/> holds its answer unless the command returns nothing.</summary>
	Completed = 1,

	/// <summary>The caller's token was canceled before the handler started or while it ran.</summary>
	Canceled = 2,

	/// <summary>
	/// The command cannot run now, and <see cref="CommandRunResult.Message"/> says why in words the caller can act on. The handler either did not
	/// start or asked for this outcome.
	/// </summary>
	Unavailable = 3,

	/// <summary>The catalog holds no command with the requested id.</summary>
	NotFound = 4,

	/// <summary>The arguments are no valid JSON object for the command, and <see cref="CommandRunResult.Message"/> names the field at fault.</summary>
	InvalidArguments = 5,

	/// <summary>The handler threw, or the run could not serialize its answer or manage its undo step.</summary>
	Failed = 6,
}

/// <summary>Reports how a command run ended, with the answer of the command, the reason of a failure and any attachments.</summary>
/// <param name="Outcome">How the run ended.</param>
/// <param name="Value">
/// The answer of the command as JSON, serialized with the rules that bind its arguments, or <see langword="null"/> when the run did not complete
/// or the command returns nothing. A command that returns <see langword="null"/> gives a JSON <c>null</c> value.
/// </param>
/// <param name="Message">The reason the run did not complete, or <see langword="null"/> when it completed.</param>
/// <param name="Exception">The exception that failed the run, or <see langword="null"/> for every other outcome.</param>
public sealed record CommandRunResult(CommandRunOutcome Outcome, JsonElement? Value = null, string? Message = null, Exception? Exception = null)
{
	/// <summary>The binary answers the handler attached, such as a viewport capture; empty unless the run completed.</summary>
	public IReadOnlyList<CommandAttachment> Attachments { get; init; } = [];
}
