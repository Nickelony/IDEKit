using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;

namespace Nickelony.Toolkit.Commands.Mcp;

/// <summary>Answers the three tool calls of an agent from a catalog, and runs a command only through the runner.</summary>
/// <remarks>
/// The catalog decides what an agent sees and runs: a command it lacks is <c>NotFound</c> even when the runner holds it, and an
/// <see cref="CommandKind.Interactive"/> command or a preset is refused before the runner is asked.
/// </remarks>
internal sealed class CommandMcpToolSet(ICommandCatalog catalog, CommandRunner runner, ILogger logger)
{
	/// <summary>The number of commands one <c>list_commands</c> call returns, so the answer stays small whatever the size of the catalog.</summary>
	internal const int PageSize = 100;

	internal const string ListCommandsName = "list_commands";
	internal const string DescribeCommandName = "describe_command";
	internal const string RunCommandName = "run_command";

	/// <summary>The text that orients an agent before it calls a tool.</summary>
	internal const string Instructions =
		"This application exposes its commands through three tools. Call list_commands to find a command, describe_command to read the arguments of one, "
		+ "and run_command to run it. A command of kind query reads state and an action changes it, so run a query after an action to check the result.";

	private const string ListSchema = """
		{"type":"object","properties":{"filter":{"type":"string","description":"Words that must all appear, in any case, in the id, kind, title or category of a command. Example: query rooms."},"offset":{"type":"integer","minimum":0,"description":"How many matching commands to skip, to read the next page."}},"additionalProperties":false}
		""";

	private const string DescribeSchema = """
		{"type":"object","properties":{"id":{"type":"string","description":"The id of the command, from list_commands."}},"required":["id"],"additionalProperties":false}
		""";

	private const string RunSchema = """
		{"type":"object","properties":{"id":{"type":"string","description":"The id of the command, from list_commands."},"arguments":{"type":"object","description":"The arguments of the command, matching the schema from describe_command. Omit to send none."}},"required":["id"],"additionalProperties":false}
		""";

	private static readonly JsonWriterOptions s_writerOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

	/// <summary>Creates the definitions of the three tools, which are the whole contract an agent reads.</summary>
	private static IList<Tool> CreateTools() =>
		[
			Define(
				ListCommandsName,
				"Lists the commands an agent can run, one per line as 'id | kind | title | category'. A query reads state and an action changes it. Long lists come in pages.",
				ListSchema,
				readOnly: true
			),

			Define(
				DescribeCommandName,
				"Returns the kind, the title and the JSON Schema of the arguments of one command.",
				DescribeSchema,
				readOnly: true
			),

			Define(
				RunCommandName,
				"Runs one command and returns its answer as JSON. A failure comes back as an error that starts with its outcome, such as NotFound, InvalidArguments or Unavailable.",
				RunSchema,
				readOnly: false
			),
		];

	private static Tool Define(string name, string description, string schema, bool readOnly)
	{
		using JsonDocument document = JsonDocument.Parse(schema);

		return new Tool
		{
			Name = name,
			Description = description,
			InputSchema = document.RootElement.Clone(),
			Annotations = new ToolAnnotations { ReadOnlyHint = readOnly, OpenWorldHint = false },
		};
	}

	/// <summary>Lists the three tools.</summary>
	internal static ListToolsResult ListTools() => new() { Tools = CreateTools() };

	/// <summary>Answers one tool call.</summary>
	/// <exception cref="McpProtocolException"><paramref name="request"/> names a tool that does not exist.</exception>
	internal async ValueTask<CallToolResult> CallToolAsync(CallToolRequestParams request, CancellationToken cancellationToken)
	{
		IDictionary<string, JsonElement> arguments = request.Arguments ?? new Dictionary<string, JsonElement>();

		try
		{
			switch (request.Name)
			{
				case ListCommandsName:
					return ListCommands(arguments);

				case DescribeCommandName:
					return DescribeCommand(arguments);

				case RunCommandName:
					return await RunCommandAsync(arguments, cancellationToken).ConfigureAwait(false);

				default:
					throw new McpProtocolException($"The tool '{request.Name}' does not exist.", McpErrorCode.InvalidParams);
			}
		}
		catch (Exception exception) when (exception is not (OperationCanceledException or McpProtocolException))
		{
			// A catalog or a schema that throws is a defect of the host, and the agent still gets an answer it can read.
			logger.LogError(exception, "The tool '{Tool}' of the agent bridge failed.", request.Name);

			return CommandMcpToolResultFactory.CreateError(nameof(CommandRunOutcome.Failed), exception.Message);
		}
	}

	private CallToolResult ListCommands(IDictionary<string, JsonElement> arguments)
	{
		if (!TryGetText(arguments, "filter", out string? filter, out string? problem) || !TryGetOffset(arguments, out int offset, out problem))
			return CommandMcpToolResultFactory.CreateError(nameof(CommandRunOutcome.InvalidArguments), problem!);

		string[] words = filter?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) ?? [];
		CommandDescriptor[] matches = [.. catalog.Descriptors.Where(descriptor => IsOffered(descriptor) && Matches(descriptor, words))];

		if (matches.Length == 0)
			return CommandMcpToolResultFactory.CreateText(words.Length == 0 ? "No command is available to an agent." : $"No command matches the filter '{filter}'.");

		if (offset >= matches.Length)
			return CommandMcpToolResultFactory.CreateText($"The offset {offset} is past the end: {matches.Length} commands match.");

		CommandDescriptor[] page = [.. matches.Skip(offset).Take(PageSize)];
		var text = new StringBuilder(string.Create(CultureInfo.InvariantCulture, $"Showing {offset + 1}-{offset + page.Length} of {matches.Length} commands."));

		foreach (CommandDescriptor descriptor in page)
			text.Append('\n').Append(descriptor.Id).Append(" | ").Append(KindName(descriptor.Kind)).Append(" | ").Append(descriptor.Title ?? "-").Append(" | ").Append(descriptor.Category ?? "-");

		if (offset + page.Length < matches.Length)
			text.Append(CultureInfo.InvariantCulture, $"\nPass offset {offset + page.Length} to read the next page, or filter to narrow the list.");

		return CommandMcpToolResultFactory.CreateText(text.ToString());
	}

	private CallToolResult DescribeCommand(IDictionary<string, JsonElement> arguments)
	{
		if (!TryGetId(arguments, out string? id, out string? problem))
			return CommandMcpToolResultFactory.CreateError(nameof(CommandRunOutcome.InvalidArguments), problem);

		if (!TryFind(id, out CommandDescriptor? descriptor))
			return NotFound(id);

		if (RefusalReason(descriptor) is { } reason)
			return Refuse(descriptor, reason);

		using var buffer = new MemoryStream();

		using (var writer = new Utf8JsonWriter(buffer, s_writerOptions))
		{
			writer.WriteStartObject();
			writer.WriteString("id", descriptor.Id);
			writer.WriteString("kind", KindName(descriptor.Kind));

			if (descriptor.Title is not null)
				writer.WriteString("title", descriptor.Title);

			if (descriptor.Category is not null)
				writer.WriteString("category", descriptor.Category);

			writer.WritePropertyName("arguments");
			descriptor.ParameterSchema.WriteTo(writer);
			writer.WriteEndObject();
		}

		return CommandMcpToolResultFactory.CreateText(Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length));
	}

	private async ValueTask<CallToolResult> RunCommandAsync(IDictionary<string, JsonElement> arguments, CancellationToken cancellationToken)
	{
		if (!TryGetId(arguments, out string? id, out string? problem))
			return CommandMcpToolResultFactory.CreateError(nameof(CommandRunOutcome.InvalidArguments), problem);

		if (!TryFind(id, out CommandDescriptor? descriptor))
			return NotFound(id);

		if (RefusalReason(descriptor) is { } reason)
			return Refuse(descriptor, reason);

		JsonElement? commandArguments =
			arguments.TryGetValue("arguments", out JsonElement given) && given.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined) ? given : null;

		CommandRunResult result = await runner.RunAsync(new CommandRunRequest(id, commandArguments), cancellationToken).ConfigureAwait(false);

		return CommandMcpToolResultFactory.CreateFromRun(result);
	}

	// An id with whitespace can name no command, and the request would refuse it, so it is a missing command here.
	private bool TryFind(string id, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out CommandDescriptor? descriptor)
	{
		descriptor = null;

		return !id.Any(char.IsWhiteSpace) && catalog.TryGetDescriptor(id, out descriptor);
	}

	private CallToolResult Refuse(CommandDescriptor descriptor, string reason)
	{
		logger.LogWarning("An agent asked for the command '{CommandId}', which the agent bridge refuses: {Reason}", descriptor.Id, reason);

		return CommandMcpToolResultFactory.CreateError(CommandMcpToolResultFactory.Refused, $"The command '{descriptor.Id}' {reason}");
	}

	private static CallToolResult NotFound(string id) =>
		CommandMcpToolResultFactory.CreateError(nameof(CommandRunOutcome.NotFound), $"No command has the id '{id}'. Use list_commands to find an id.");

	private static bool IsOffered(CommandDescriptor descriptor) => RefusalReason(descriptor) is null;

	// A preset hides arguments an agent can pass itself, and an interactive command waits for a person who is not there.
	private static string? RefusalReason(CommandDescriptor descriptor)
	{
		if (descriptor.IsPreset)
		{
			return "is a preset, which fills in the arguments of another command for a key or a menu. Run that command and pass the arguments yourself.";
		}

		return descriptor.Kind == CommandKind.Interactive
			? "is interactive, which means it needs a person at the application, so an agent cannot run it."
			: null;
	}

	private static bool Matches(CommandDescriptor descriptor, string[] words)
	{
		string text = $"{descriptor.Id} {KindName(descriptor.Kind)} {descriptor.Title} {descriptor.Category}";

		return words.All(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));
	}

	private static string KindName(CommandKind kind) =>
		kind switch
		{
			CommandKind.Query => "query",
			CommandKind.Action => "action",
			_ => "interactive",
		};

	private static bool TryGetText(IDictionary<string, JsonElement> arguments, string name, out string? text, out string? problem)
	{
		text = null;
		problem = null;

		if (!arguments.TryGetValue(name, out JsonElement value) || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
			return true;

		if (value.ValueKind != JsonValueKind.String)
		{
			problem = $"'{name}' must be a string.";

			return false;
		}

		text = value.GetString();

		return true;
	}

	private static bool TryGetId(IDictionary<string, JsonElement> arguments, out string id, out string problem)
	{
		id = string.Empty;

		if (!TryGetText(arguments, "id", out string? text, out string? invalid))
		{
			problem = invalid!;

			return false;
		}

		if (string.IsNullOrEmpty(text))
		{
			problem = "'id' is required. Use list_commands to find an id.";

			return false;
		}

		id = text;
		problem = string.Empty;

		return true;
	}

	private static bool TryGetOffset(IDictionary<string, JsonElement> arguments, out int offset, out string? problem)
	{
		offset = 0;
		problem = null;

		if (!arguments.TryGetValue("offset", out JsonElement value) || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
			return true;

		if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out offset) && offset >= 0)
			return true;

		offset = 0;
		problem = "'offset' must be a whole number from 0.";

		return false;
	}
}
