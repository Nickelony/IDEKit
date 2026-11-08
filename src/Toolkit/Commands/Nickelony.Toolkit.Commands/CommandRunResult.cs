using System.Text.Json;

namespace Nickelony.Toolkit.Commands;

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
