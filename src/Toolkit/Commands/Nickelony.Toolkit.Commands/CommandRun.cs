using System.Text.Json;

namespace Nickelony.Toolkit.Commands;

/// <summary>The complete input of one command run: the id of the command and its arguments as JSON.</summary>
/// <remarks>
/// The request keeps a detached copy of the arguments, so the caller may dispose the document that the element came from. Equality compares the
/// arguments by identity, because a JSON element has no value equality.
/// </remarks>
public sealed record CommandRunRequest
{
	/// <param name="commandId">The id of the command to run.</param>
	/// <param name="arguments">
	/// The arguments as a JSON object, or <see langword="null"/> when the caller gives none. A JSON <c>null</c> reads as none, so a command whose
	/// every parameter has a default runs without arguments.
	/// </param>
	/// <exception cref="ArgumentException"><paramref name="commandId"/> is <see langword="null"/>, empty or whitespace-only.</exception>
	public CommandRunRequest(string commandId, JsonElement? arguments = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(commandId);

		CommandId = commandId;
		Arguments = arguments?.Clone();
	}

	/// <summary>The id of the command to run.</summary>
	public string CommandId { get; }

	/// <summary>The arguments as a JSON object, or <see langword="null"/> when the caller gave none.</summary>
	public JsonElement? Arguments { get; }

	/// <summary>Creates a request whose arguments are the JSON form of a record, written with the rules that the runner binds with.</summary>
	/// <typeparam name="TArguments">The arguments record of the command.</typeparam>
	/// <param name="commandId">The id of the command to run.</param>
	/// <param name="arguments">The arguments to serialize.</param>
	/// <returns>The request.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="arguments"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="commandId"/> is <see langword="null"/>, empty or whitespace-only.</exception>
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
