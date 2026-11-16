using System.Text.Json;

namespace Nickelony.Toolkit.Commands.Mcp;

/// <summary>
/// Describes a tool that a host adds to the bridge beside the built-in ones: its name, what an agent
/// reads about it, and its handler.
/// </summary>
/// <remarks>
/// A tool of this kind serves any job that needs more than one command at a time, such as running a script
/// of commands in one call. The built-in tools stay as they are, and a bridge without an extra tool lists the tools
/// it always listed.
/// </remarks>
public sealed class CommandMcpToolDescriptor
{
	private const int MaxNameLength = 64;

	/// <param name="name">The name of the tool: from one to 64 letters, digits, <c>_</c> or <c>-</c>.</param>
	/// <param name="description">What the tool does, in words an agent reads when it lists the tools.</param>
	/// <param name="inputSchema">The JSON Schema of the arguments of the tool, an object schema.</param>
	/// <param name="callAsync">
	/// Answers one call. It runs on a bridge thread, and an exception it throws ends the call as <c>Failed</c>.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="description"/> or <paramref name="callAsync"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="name"/> is not a valid tool name, or <paramref name="inputSchema"/> is not a JSON object.
	/// </exception>
	public CommandMcpToolDescriptor(
		string name,
		string description,
		JsonElement inputSchema,
		Func<CommandMcpToolRequest, CancellationToken, Task<CommandMcpToolResult>> callAsync
	)
	{
		ArgumentException.ThrowIfNullOrEmpty(name);

		ArgumentNullException.ThrowIfNull(description);
		ArgumentNullException.ThrowIfNull(callAsync);

		if (name.Length > MaxNameLength || !name.All(static character => char.IsAsciiLetterOrDigit(character) || character is '_' or '-'))
		{
			throw new ArgumentException(
				$"The tool name '{name}' must be from 1 to {MaxNameLength} letters, digits, underscores or hyphens.",
				nameof(name)
			);
		}

		if (inputSchema.ValueKind != JsonValueKind.Object)
			throw new ArgumentException("The input schema must be a JSON object.", nameof(inputSchema));

		Name = name;
		Description = description;
		InputSchema = inputSchema.Clone();
		CallAsync = callAsync;
	}

	/// <summary>The name of the tool, which an agent calls.</summary>
	public string Name { get; }

	/// <summary>What the tool does, in words an agent reads when it lists the tools.</summary>
	public string Description { get; }

	/// <summary>The JSON Schema of the arguments of the tool.</summary>
	public JsonElement InputSchema { get; }

	/// <summary>
	/// Whether the tool only reads state, which a client reads as a hint to allow it without allowing a tool
	/// that changes state.
	/// </summary>
	/// <remarks>
	/// The hint is the host's word, as the annotation of the built-in tools is. A tool that runs commands can change
	/// state whatever the hint says.
	/// </remarks>
	public bool IsReadOnly { get; init; }

	/// <summary>Answers one call of an agent, which only the bridge makes.</summary>
	internal Func<CommandMcpToolRequest, CancellationToken, Task<CommandMcpToolResult>> CallAsync { get; }
}
