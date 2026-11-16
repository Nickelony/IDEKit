using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace Nickelony.Toolkit.Commands;

/// <summary>The complete input of one command run: the id of the command and its arguments as JSON.</summary>
/// <remarks>
/// The request keeps a detached copy of the arguments, so the caller
/// may dispose the document that the element came from. Two requests are equal when they print the same text; the
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/CommandsGuide.md#the-text-form-and-replay">commands guide</see>
/// owns that form.
/// </remarks>
public sealed record CommandRunRequest
{
	private readonly string? _argumentsText;

	/// <param name="commandId">The id of the command to run.</param>
	/// <param name="arguments">
	/// The arguments as a JSON value, normally an object,
	/// or <see langword="null"/> when the caller gives none. A JSON <c>null</c> and an undefined element read
	/// as none when the command binds, so a command whose every parameter has a default runs without arguments.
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

	/// <summary>
	/// The arguments as a JSON value, normally an object, or <see langword="null"/> when the caller gave none.
	/// </summary>
	public JsonElement? Arguments { get; }

	/// <summary>
	/// Reads the text form of a request, which a person may have typed: the id, and after whitespace the arguments
	/// as one JSON value.
	/// </summary>
	/// <returns>
	/// <see langword="true"/> when the text is a request; otherwise, <see langword="false"/>,
	/// and <paramref name="error"/> holds a sentence that a caller can show.
	/// </returns>
	/// <remarks>
	/// The method never throws for text. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/CommandsGuide.md#the-text-form-and-replay">commands guide</see>
	/// lists what it refuses.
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
	/// <returns>
	/// The id alone when the request has no arguments; otherwise, the id, a space and the compact JSON
	/// of the arguments.
	/// </returns>
	public override string ToString() => _argumentsText is null ? CommandId : $"{CommandId} {_argumentsText}";

	/// <summary>Determines whether another request prints the same text.</summary>
	/// <param name="other">The request to compare with.</param>
	/// <returns>
	/// <see langword="true"/> when the ids are equal and the arguments
	/// print the same; otherwise, <see langword="false"/>.
	/// </returns>
	public bool Equals(CommandRunRequest? other)
	{
		return other is not null
			&& string.Equals(CommandId, other.CommandId, StringComparison.Ordinal)
			&& string.Equals(_argumentsText, other._argumentsText, StringComparison.Ordinal);
	}

	/// <summary>Returns a hash code that agrees with <see cref="Equals(CommandRunRequest?)"/>.</summary>
	/// <returns>The hash code.</returns>
	public override int GetHashCode() => HashCode.Combine(CommandId, _argumentsText);

	/// <summary>
	/// Creates a request whose arguments are the JSON form of a record, written with the rules that the runner
	/// binds with.
	/// </summary>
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
