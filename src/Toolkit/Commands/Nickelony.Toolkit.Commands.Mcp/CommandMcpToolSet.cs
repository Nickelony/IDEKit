using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;

namespace Nickelony.Toolkit.Commands.Mcp;

/// <summary>
/// Answers the tool calls of an agent from the catalog of a runner, and runs a command only through the runner.
/// </summary>
/// <remarks>
/// <para>
/// The host's rule decides what an agent sees and runs: a command it rejects is <c>NotFound</c>
/// even when the runner holds it, and an <see cref="CommandKind.Interactive"/> command or a preset is refused
/// before the runner is asked.
/// </para>
/// <para>
/// One command that changes state runs at a time across all sessions, because the undo step of the host cannot nest
/// runs that overlap. A query runs beside it. The runner holds no queue, since a queue would deadlock an interactive
/// handler that waits for a dialog which runs an action.
/// </para>
/// </remarks>
internal sealed class CommandMcpToolSet(
	CommandRunner runner,
	Func<CommandDescriptor, bool> isExposed,
	CommandMcpServerOptions options,
	ILogger logger,
	TimeSpan? noticeInterval = null
) : IDisposable
{
	/// <summary>
	/// The number of commands one <c>list_commands</c> call returns, so the answer stays small whatever the size
	/// of the catalog.
	/// </summary>
	internal const int PageSize = 100;

	/// <summary>
	/// The characters of a description that one line of <c>list_commands</c> shows before it is cut, so a long listing
	/// stays small.
	/// </summary>
	internal const int MaxListedDescriptionCharacters = 200;

	private const int MaxKeyEchoCharacters = 64;

	private const int MaxKeysEchoed = 5;

	internal const string ListCommandsName = "list_commands";
	internal const string DescribeCommandName = "describe_command";
	internal const string RunCommandName = "run_command";
	internal const string QueryCommandName = "query_command";
	internal const string RunBatchName = "run_batch";

	/// <summary>The most commands one <c>run_batch</c> call takes, which the schema repeats as <c>maxItems</c>.</summary>
	internal const int MaxBatchCommands = 100;

	/// <summary>The longest title of a batch, in characters, which the schema repeats as <c>maxLength</c>.</summary>
	internal const int MaxBatchTitleCharacters = 100;

	/// <summary>The text that orients an agent before it calls a tool.</summary>
	internal const string Instructions =
		"This application exposes its commands through tools. Call list_commands to find a command and read what it does, describe_command to read "
		+ "the whole description, the arguments and the answer of one or several, and run_command to run it. A command of kind query reads state and an action changes it, so run "
		+ "a query after an action to check the result. query_command runs a command of kind query and nothing else, so prefer it to read state.";

	/// <summary>The sentence that tells an agent about <c>run_batch</c>, for a server whose runner runs batches.</summary>
	internal const string BatchInstructions =
		"run_batch runs several commands as one change that the user undoes in one step, and keeps none of them when one fails, so prefer it for an edit "
		+ "that takes several commands. With preview set, it runs them, answers what each returned and takes them all back, so you can check an edit before you make it.";

	/// <summary>
	/// Describes the approval policy to an agent, for a server whose host asks the user before a command runs.
	/// </summary>
	/// <param name="timeout">How long the bridge waits for the user.</param>
	/// <param name="refusalCooldown">How long the bridge holds back the question after a refusal.</param>
	internal static string ApprovalInstructions(TimeSpan timeout, TimeSpan refusalCooldown)
	{
		string refusal =
			refusalCooldown > TimeSpan.Zero
				? $"If they refuse, the call returns Refused and the bridge asks no more about that command for {Duration(refusalCooldown)}, so do not call it again at once: "
					+ "tell the user what you need instead. If they do not answer in time, the call returns Refused too, and a later call asks again."
				: "If they refuse, or do not answer in time, the call returns Refused and does not run the command; call it again to ask again.";

		return "The user at the application approves the commands you run: the first run_command or query_command call for a command asks them and waits up to "
			+ Duration(timeout)
			+ " for the answer. A command they approve for the session runs without another question for the rest of it, and one they approve once asks again on your next call. "
			+ refusal
			+ " list_commands and describe_command never ask.";
	}

	private const string ListSchema = """
		{"type":"object","properties":{"filter":{"type":"string","description":"Words that must all appear, in any case, in the id, kind, title, category, description or search aliases of a command. Example: query rooms."},"offset":{"type":"integer","minimum":0,"description":"How many matching commands to skip, to read the next page."}},"additionalProperties":false}
		""";

	private const string DescribeSchema = """
		{"type":"object","properties":{"id":{"type":"string","description":"The id of the command, from list_commands."},"ids":{"type":"array","items":{"type":"string"},"minItems":1,"maxItems":50,"description":"The ids of several commands, to read them in one call. Give id or ids, not both."}},"additionalProperties":false}
		""";

	/// <summary>
	/// The most ids one <c>describe_command</c> call takes, which the schema repeats as <c>maxItems</c>.
	/// </summary>
	internal const int MaxDescribedIds = 50;

	private const string RunSchema = """
		{"type":"object","properties":{"id":{"type":"string","description":"The id of the command, from list_commands."},"arguments":{"type":"object","description":"The arguments of the command, matching the schema from describe_command. Omit to send none."}},"required":["id"],"additionalProperties":false}
		""";

	private const string BatchSchema = """
		{"type":"object","properties":{"commands":{"type":"array","minItems":1,"maxItems":100,"items":{"type":"object","properties":{"id":{"type":"string","description":"The id of the command, from list_commands."},"arguments":{"type":"object","description":"The arguments of the command, matching the schema from describe_command. Omit to send none."}},"required":["id"],"additionalProperties":false},"description":"The commands to run, in this order. A command of kind query reads the state that the commands before it left."},"preview":{"type":"boolean","description":"true to run the commands, answer what each returned and then take them all back, so nothing is kept. Omit or false to keep them."},"title":{"type":"string","maxLength":100,"description":"A short name for the change, which the user sees in the undo menu, such as: Raise the floor of three rooms. Omit to name it after the commands."}},"required":["commands"],"additionalProperties":false}
		""";

	private readonly SemaphoreSlim _actionGate = new(1, 1);
	private readonly TimeSpan _noticeInterval = noticeInterval ?? CommandMcpApprovalGate.DefaultNoticeInterval;

	/// <summary>
	/// Runs an action on the thread of the handlers of the runner, where the approval callback is called.
	/// </summary>
	internal Task InvokeOnHandlerThreadAsync(Action callback, CancellationToken cancellationToken) =>
		runner.InvokeOnHandlerThreadAsync(callback, cancellationToken);

	/// <summary>
	/// The turn that the sessions share so the user is asked one question at a time; a callback that is abandoned
	/// releases it late.
	/// </summary>
	internal SemaphoreSlim ApprovalTurn { get; } = new(1, 1);

	/// <summary>
	/// The refusals that the sessions share, keyed by the client and the command, so an agent that reconnects is not asked at once
	/// about a command that the user refused it a moment ago.
	/// </summary>
	internal CommandMcpRefusalTracker RefusalHold { get; } = new(options.RefusalCooldown, TimeProvider.System);

	/// <summary>Whether the bridge offers <c>run_batch</c>, which it does when the runner runs batches.</summary>
	internal bool OffersBatches => runner.SupportsBatches;

	/// <summary>Creates the definitions of the tools, which are the whole contract an agent reads.</summary>
	/// <param name="offersBatches">Whether the list holds <c>run_batch</c>.</param>
	private static List<Tool> CreateTools(bool offersBatches)
	{
		List<Tool> tools =
		[
			Define(
				name: ListCommandsName,

				description: "Lists the commands an agent can run, one per line as 'id | kind | title | category | description'. A query reads state and an action changes it. "
					+ "A dash means none, and a long description is cut, so call describe_command for the whole text. Long lists come in pages.",

				schema: ListSchema,
				readOnly: true
			),

			Define(
				name: DescribeCommandName,

				description: "Returns the kind, the title, the category, the whole description, the JSON Schema of the arguments and, for a command that answers with data, "
					+ "the JSON Schema of the answer. Pass id for one command, or ids for up to 50 and read the descriptions in one JSON array, where an id that cannot be described has an error member.",

				schema: DescribeSchema,
				readOnly: true
			),

			Define(
				name: RunCommandName,

				description: "Runs one command and returns its answer as JSON. The application runs one action at a time, so a call that changes state waits for the one before it. "
					+ "A failure comes back as an error that starts with its outcome: NotFound, InvalidArguments, Unavailable, Canceled, Failed, Refused or TooLarge.",

				schema: RunSchema,
				readOnly: false
			),

			Define(
				name: QueryCommandName,

				description: "Runs one command of kind query and returns its answer as JSON. It reads state and never changes it, so a client can allow this tool without allowing run_command. "
					+ "A command of kind action is refused with Refused, and the answer names run_command. Failures start with their outcome, as they do for run_command.",

				schema: RunSchema,
				readOnly: true
			),
		];

		if (offersBatches)
		{
			tools.Add(
				Define(
					name: RunBatchName,

					description: "Runs several commands in order as one change that the user undoes in one step, all or nothing: when one does not complete, "
						+ "the commands before it are taken back and the error names the one that failed, starting with its outcome. With preview true, it runs them all, "
						+ "returns what each answered and takes them back, so nothing is kept; an effect outside the undo history, such as a saved file, is not taken back. "
						+ "Every command is checked before any runs, and each needs the approval it needs in run_command.",

					schema: BatchSchema,
					readOnly: false
				)
			);
		}

		return tools;
	}

	private static Tool Define(string name, string description, string schema, bool readOnly)
	{
		using var document = JsonDocument.Parse(schema);

		return new Tool
		{
			Name = name,
			Description = description,
			InputSchema = document.RootElement.Clone(),
			Annotations = new ToolAnnotations { ReadOnlyHint = readOnly, OpenWorldHint = false },
		};
	}

	/// <summary>Tells whether a name is the name of a built-in tool.</summary>
	/// <remarks>
	/// <c>run_batch</c> counts whether or not the runner runs batches, so a host tool never takes its name.
	/// </remarks>
	internal static bool IsBuiltInTool(string name) =>
		name is ListCommandsName or DescribeCommandName or RunCommandName or QueryCommandName or RunBatchName;

	/// <summary>Lists the built-in tools, and then the tools that the host added.</summary>
	internal ListToolsResult ListTools()
	{
		List<Tool> tools = CreateTools(OffersBatches);

		foreach (CommandMcpToolDescriptor extra in options.ExtraTools)
		{
			tools.Add(
				new Tool
				{
					Name = extra.Name,
					Description = extra.Description,
					InputSchema = extra.InputSchema,
					Annotations = new ToolAnnotations { ReadOnlyHint = extra.IsReadOnly, OpenWorldHint = false },
				}
			);
		}

		return new ListToolsResult { Tools = tools };
	}

	/// <summary>Releases the turn of the actions, once no session can call a tool any more.</summary>
	public void Dispose() => _actionGate.Dispose();

	/// <summary>Answers one tool call.</summary>
	/// <param name="request">The call.</param>
	/// <param name="approvals">The approvals of the session that sent the call.</param>
	/// <param name="clientName">The name the client of that session gave itself, or an empty string.</param>
	/// <param name="progress">
	/// Receives the progress of the call when the client sent a progress token, or <see langword="null"/>.
	/// </param>
	/// <param name="cancellationToken">A token that is canceled when the call, the session or the server ends.</param>
	/// <exception cref="McpProtocolException"><paramref name="request"/> names a tool that does not exist.</exception>
	internal async ValueTask<CallToolResult> CallToolAsync(
		CallToolRequestParams request,
		CommandMcpApprovalGate approvals,
		string clientName,
		IProgress<CommandProgress>? progress,
		CancellationToken cancellationToken
	)
	{
		IDictionary<string, JsonElement> arguments = request.Arguments ?? new Dictionary<string, JsonElement>();

		try
		{
			return request.Name switch
			{
				ListCommandsName => ListCommands(arguments),
				DescribeCommandName => DescribeCommand(arguments),

				RunCommandName => await RunCommandAsync(arguments, approvals, clientName, queriesOnly: false, progress, cancellationToken)
					.ConfigureAwait(false),

				QueryCommandName => await RunCommandAsync(arguments, approvals, clientName, queriesOnly: true, progress, cancellationToken)
					.ConfigureAwait(false),

				RunBatchName when OffersBatches => await RunBatchAsync(arguments, approvals, clientName, progress, cancellationToken).ConfigureAwait(false),

				_ => await CallExtraToolAsync(request, arguments, approvals, clientName, progress, cancellationToken).ConfigureAwait(false),
			};
		}
		catch (Exception exception) when (exception is not (OperationCanceledException or McpProtocolException))
		{
			// A catalog, a rule or a schema that throws is a defect of the host, and the agent still gets an answer it can read. The call exposes nothing.
			logger.LogError(exception, "The tool '{Tool}' of the agent bridge failed.", request.Name);
			return CommandMcpToolResultFactory.CreateError(nameof(CommandRunOutcome.Failed), exception.Message);
		}
	}

	// A tool the host added runs its handler, which reaches the commands through the same policy as run_command does.
	private async ValueTask<CallToolResult> CallExtraToolAsync(
		CallToolRequestParams request,
		IDictionary<string, JsonElement> arguments,
		CommandMcpApprovalGate approvals,
		string clientName,
		IProgress<CommandProgress>? progress,
		CancellationToken cancellationToken
	)
	{
		CommandMcpToolDescriptor? tool =
			options.ExtraTools.FirstOrDefault(extra => string.Equals(extra.Name, request.Name, StringComparison.Ordinal))
			?? throw new McpProtocolException($"The tool '{request.Name}' does not exist.", McpErrorCode.InvalidParams);

		if (!TryGetKnownKeys(tool, arguments, out string? problem))
			return CommandMcpToolResultFactory.CreateError(nameof(CommandRunOutcome.InvalidArguments), problem);

		JsonElement argumentsObject = JsonSerializer.SerializeToElement(arguments);

		// An allow-once answer covers the run that the question was for, so a tool that asks and then runs is asked once for that call.
		var grants = new CommandMcpGrantTracker();

		var toolContext = new CommandMcpToolContext(
			arguments: argumentsObject,
			listCommands: () => [.. runner.Catalog.Descriptors.Where(IsOffered)],

			runCommandAsync: async (id, commandArguments, token) =>
			{
				var nested = new Dictionary<string, JsonElement> { ["id"] = JsonSerializer.SerializeToElement(id) };

				if (commandArguments is { } given)
					nested["arguments"] = given;

				CallToolResult result = await RunCommandAsync(
						arguments: nested,
						approvals,
						clientName,
						queriesOnly: false,
						progress,
						cancellationToken: token,
						grants
					)
					.ConfigureAwait(false);

				return ToToolResult(result);
			},

			ensureApprovedAsync: (id, commandArguments, token) =>
				EnsureApprovedAsync(id, commandArguments, approvals, clientName, progress, grants, cancellationToken: token)
		);

		CommandMcpToolResult answer = await tool.HandlerAsync(toolContext, cancellationToken).ConfigureAwait(false);

		if (answer.IsError)
			return new CallToolResult { IsError = true, Content = [new TextContentBlock { Text = answer.Text }] };

		return CommandMcpToolResultFactory.TooLargeText(answer.Text, options.MaxTextBytes) ?? CommandMcpToolResultFactory.CreateText(answer.Text);
	}

	// A tool that declares additionalProperties false takes only the members of its schema, as the built-in tools do, and a misspelled member would
	// otherwise be dropped without a word. Only the top level is read, as for a command.
	private static bool TryGetKnownKeys(
		CommandMcpToolDescriptor tool,
		IDictionary<string, JsonElement> arguments,
		[NotNullWhen(false)] out string? problem
	)
	{
		problem = null;

		if (
			!tool.InputSchema.TryGetProperty("additionalProperties", out JsonElement additional)
			|| additional.ValueKind != JsonValueKind.False
			|| !tool.InputSchema.TryGetProperty("properties", out JsonElement properties)
			|| properties.ValueKind != JsonValueKind.Object
		)
		{
			return true;
		}

		string[] allowed = [.. properties.EnumerateObject().Select(property => property.Name)];

		return TryGetKnownKeys(arguments, tool: tool.Name, allowed, out problem);
	}

	// The question of a run, asked without the run, for a tool that keeps the wait for the user out of its own clock.
	private async Task<CommandMcpToolResult?> EnsureApprovedAsync(
		string id,
		JsonElement? commandArguments,
		CommandMcpApprovalGate approvals,
		string clientName,
		IProgress<CommandProgress>? progress,
		CommandMcpGrantTracker grants,
		CancellationToken cancellationToken
	)
	{
		if (!TryFind(id, out CommandDescriptor? descriptor))
			return ToToolResult(NotFound(id));

		if (RefusalReason(descriptor) is { } reason)
			return ToToolResult(Refuse(descriptor, reason));

		if (!approvals.IsEnabled)
			return null;

		CallToolResult? refusal = await AskAsync(descriptor, commandArguments, approvals, clientName, progress, cancellationToken, grants)
			.ConfigureAwait(false);

		return refusal is null ? null : ToToolResult(refusal);
	}

	private static CommandMcpToolResult ToToolResult(CallToolResult result) =>
		new(string.Concat(result.Content.OfType<TextContentBlock>().Select(block => block.Text)), result.IsError == true);

	private CallToolResult ListCommands(IDictionary<string, JsonElement> arguments)
	{
		if (
			!TryGetKnownKeys(arguments, tool: ListCommandsName, allowed: ["filter", "offset"], out string? problem)
			|| !TryGetText(arguments, name: "filter", text: out string? filter, out problem)
			|| !TryGetOffset(arguments, out int offset, out problem)
		)
		{
			return CommandMcpToolResultFactory.CreateError(nameof(CommandRunOutcome.InvalidArguments), problem!);
		}

		string[] words = filter?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) ?? [];
		CommandDescriptor[] matches = [.. runner.Catalog.Descriptors.Where(descriptor => IsOffered(descriptor) && Matches(descriptor, words))];

		if (matches.Length == 0)
		{
			return CommandMcpToolResultFactory.CreateText(
				words.Length == 0 ? "No command is available to an agent." : $"No command matches the filter '{filter}'."
			);
		}

		if (offset >= matches.Length)
			return CommandMcpToolResultFactory.CreateText($"The offset {offset} is past the end: {matches.Length} commands match.");

		CommandDescriptor[] page = [.. matches.Skip(offset).Take(PageSize)];

		var text = new StringBuilder(
			string.Create(CultureInfo.InvariantCulture, $"Showing {offset + 1}-{offset + page.Length} of {matches.Length} commands.")
		);

		foreach (CommandDescriptor descriptor in page)
		{
			text.Append('\n')
				.Append(Cell(descriptor.Id))
				.Append(" | ")
				.Append(KindName(descriptor.Kind))
				.Append(" | ")
				.Append(Cell(descriptor.Title))
				.Append(" | ")
				.Append(Cell(descriptor.Category))
				.Append(" | ")
				.Append(Cell(descriptor.Description, MaxListedDescriptionCharacters));
		}

		if (offset + page.Length < matches.Length)
			text.Append(CultureInfo.InvariantCulture, $"\nPass offset {offset + page.Length} to read the next page, or filter to narrow the list.");

		return CommandMcpToolResultFactory.CreateText(text.ToString());
	}

	private CallToolResult DescribeCommand(IDictionary<string, JsonElement> arguments)
	{
		if (!TryGetKnownKeys(arguments, tool: DescribeCommandName, allowed: ["id", "ids"], out string? problem))
			return CommandMcpToolResultFactory.CreateError(nameof(CommandRunOutcome.InvalidArguments), problem);

		bool givesIds = arguments.TryGetValue("ids", out JsonElement ids) && ids.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined);
		bool givesId = arguments.TryGetValue("id", out JsonElement id) && id.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined);

		if (givesIds && givesId)
		{
			return CommandMcpToolResultFactory.CreateError(
				nameof(CommandRunOutcome.InvalidArguments),
				"Give 'id' for one command or 'ids' for several, not both."
			);
		}

		if (givesIds)
			return DescribeCommands(ids);

		if (!TryGetId(arguments, out string? singleId, out problem))
			return CommandMcpToolResultFactory.CreateError(nameof(CommandRunOutcome.InvalidArguments), problem);

		if (!TryFind(singleId, out CommandDescriptor? descriptor))
			return NotFound(singleId);

		if (RefusalReason(descriptor) is { } reason)
			return Refuse(descriptor, reason);

		return CommandMcpToolResultFactory.CreateText(CommandMcpToolResultFactory.ToJson(writer => WriteDescription(writer, descriptor)));
	}

	// One entry for each id, in order, so a missing or refused command does not hide the others.
	private CallToolResult DescribeCommands(JsonElement ids)
	{
		if (ids.ValueKind != JsonValueKind.Array)
			return CommandMcpToolResultFactory.CreateError(nameof(CommandRunOutcome.InvalidArguments), "'ids' must be an array of command ids.");

		int count = ids.GetArrayLength();

		if (count is 0 or > MaxDescribedIds)
		{
			return CommandMcpToolResultFactory.CreateError(
				nameof(CommandRunOutcome.InvalidArguments),
				$"'ids' must hold from 1 to {MaxDescribedIds} command ids, and this holds {count}."
			);
		}

		string[] requested = new string[count];
		int index = 0;

		foreach (JsonElement element in ids.EnumerateArray())
		{
			if (!TryGetId(new Dictionary<string, JsonElement> { ["id"] = element }, out string? id, out string? problem))
				return CommandMcpToolResultFactory.CreateError(nameof(CommandRunOutcome.InvalidArguments), $"In 'ids': {problem}");

			requested[index++] = id;
		}

		return CommandMcpToolResultFactory.CreateText(
			CommandMcpToolResultFactory.ToJson(writer =>
			{
				writer.WriteStartArray();

				foreach (string id in requested)
					WriteDescriptionOrFailure(writer, id);

				writer.WriteEndArray();
			})
		);
	}

	private void WriteDescriptionOrFailure(Utf8JsonWriter writer, string id)
	{
		if (!TryFind(id, out CommandDescriptor? descriptor))
		{
			WriteFailure(
				writer,
				id,
				error: nameof(CommandRunOutcome.NotFound),
				message: $"No command has the id '{id}'. Use list_commands to find an id."
			);

			return;
		}

		if (RefusalReason(descriptor) is { } reason)
		{
			logger.LogWarning("An agent asked for the command '{CommandId}', which the agent bridge refuses: {Reason}", descriptor.Id, reason);
			WriteFailure(writer, id, error: CommandMcpToolResultFactory.Refused, message: $"The command '{descriptor.Id}' {reason}");

			return;
		}

		WriteDescription(writer, descriptor);
	}

	private static void WriteFailure(Utf8JsonWriter writer, string id, string error, string message)
	{
		writer.WriteStartObject();

		writer.WriteString("id", id);
		writer.WriteString("error", error);
		writer.WriteString("message", message);

		writer.WriteEndObject();
	}

	private static void WriteDescription(Utf8JsonWriter writer, CommandDescriptor descriptor)
	{
		writer.WriteStartObject();

		writer.WriteString("id", descriptor.Id);
		writer.WriteString("kind", KindName(descriptor.Kind));

		if (descriptor.Title is not null)
			writer.WriteString("title", descriptor.Title);

		if (descriptor.Category is not null)
			writer.WriteString("category", descriptor.Category);

		if (descriptor.Description is not null)
			writer.WriteString("description", descriptor.Description);

		writer.WritePropertyName("arguments");
		descriptor.ParameterSchema.WriteTo(writer);

		if (descriptor.ResultSchema is { } resultSchema)
		{
			writer.WritePropertyName("result");
			resultSchema.WriteTo(writer);
		}

		writer.WriteEndObject();
	}

	private async ValueTask<CallToolResult> RunCommandAsync(
		IDictionary<string, JsonElement> arguments,
		CommandMcpApprovalGate approvals,
		string clientName,
		bool queriesOnly,
		IProgress<CommandProgress>? progress,
		CancellationToken cancellationToken,
		CommandMcpGrantTracker? grants = null
	)
	{
		if (
			!TryGetKnownKeys(arguments, tool: queriesOnly ? QueryCommandName : RunCommandName, allowed: ["id", "arguments"], out string? problem)
			|| !TryGetId(arguments, out string? id, out problem)
		)
		{
			return CommandMcpToolResultFactory.CreateError(nameof(CommandRunOutcome.InvalidArguments), problem);
		}

		JsonElement? commandArguments =
			arguments.TryGetValue("arguments", out JsonElement given) && given.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)
				? given
				: null;

		// An allowance of allow-once covers one run, so it is spent here, before any refusal below ends the call without using it, and a later
		// run of the same request that nobody asked about is asked about.
		bool allowedOnce =
			grants?.TryConsume(runner.Catalog.TryGetDescriptor(id, out CommandDescriptor? known) ? known.Id : id, commandArguments) == true;

		if (!TryFind(id, out CommandDescriptor? descriptor))
			return NotFound(id);

		if (RefusalReason(descriptor) is { } reason)
			return Refuse(descriptor, reason);

		// The refusal comes before the question to the user, because an action never runs through this tool.
		if (queriesOnly && descriptor.Kind != CommandKind.Query)
			return Refuse(descriptor, $"changes state, so {QueryCommandName} does not run it. Use {RunCommandName} to run it.");

		var request = new CommandRunRequest(descriptor.Id, commandArguments);

		// The user is asked before the turn of the actions, so a question nobody answers holds no other agent's action back.
		// A run that the user allowed once, through the question of the same tool call, needs no second question.
		if (
			approvals.IsEnabled
			&& !allowedOnce
			&& await AskAsync(descriptor, commandArguments, approvals, clientName, progress, cancellationToken).ConfigureAwait(false) is { } refusal
		)
		{
			return refusal;
		}

		// A query changes nothing, so it needs no turn.
		if (descriptor.Kind == CommandKind.Query)
		{
			return CommandMcpToolResultFactory.CreateFromRun(
				result: await RunAsync(request, progress, cancellationToken).ConfigureAwait(false),
				maxAttachmentBytes: options.MaxAttachmentBytes,
				maxTextBytes: options.MaxTextBytes,
				descriptor,
				arguments: commandArguments
			);
		}

		try
		{
			await WaitForTurnAsync($"Waiting for another action to finish before '{descriptor.Id}' can run.", progress, cancellationToken)
				.ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			return CommandMcpToolResultFactory.CreateError(
				nameof(CommandRunOutcome.Canceled),
				"The call was canceled while it waited for the action before it."
			);
		}

		try
		{
			return CommandMcpToolResultFactory.CreateFromRun(
				result: await RunAsync(request, progress, cancellationToken).ConfigureAwait(false),
				maxAttachmentBytes: options.MaxAttachmentBytes,
				maxTextBytes: options.MaxTextBytes,
				descriptor,
				arguments: commandArguments
			);
		}
		finally
		{
			_actionGate.Release();
		}
	}

	// Every command is found, allowed by the policy and approved before the first runs, so a batch that the agent may not run changes nothing. The
	// batch then takes the turn of the actions once, because its runs are one step that no other action may split.
	private async ValueTask<CallToolResult> RunBatchAsync(
		IDictionary<string, JsonElement> arguments,
		CommandMcpApprovalGate approvals,
		string clientName,
		IProgress<CommandProgress>? progress,
		CancellationToken cancellationToken
	)
	{
		if (!TryReadBatch(arguments, out List<(string Id, JsonElement? Arguments)>? entries, out bool preview, out string? title, out string? problem))
			return CommandMcpToolResultFactory.CreateError(nameof(CommandRunOutcome.InvalidArguments), problem);

		var descriptors = new CommandDescriptor[entries.Count];

		for (int index = 0; index < entries.Count; index++)
		{
			string position = DescribeEntry(index, entries.Count);

			if (!TryFind(entries[index].Id, out CommandDescriptor? descriptor))
			{
				return CommandMcpToolResultFactory.CreateError(
					nameof(CommandRunOutcome.NotFound),
					$"{position}: no command has the id '{entries[index].Id}'. Use list_commands to find an id. No command ran."
				);
			}

			if (RefusalReason(descriptor) is { } reason)
			{
				logger.LogWarning("An agent asked for the command '{CommandId}', which the agent bridge refuses: {Reason}", descriptor.Id, reason);

				return CommandMcpToolResultFactory.CreateError(
					CommandMcpToolResultFactory.Refused,
					$"{position}: the command '{descriptor.Id}' {reason} No command ran."
				);
			}

			descriptors[index] = descriptor;
		}

		var batch = new CommandBatchRequest([.. entries.Select((entry, index) => new CommandRunRequest(descriptors[index].Id, entry.Arguments))])
		{
			Title = title,
			Preview = preview,
		};

		if (approvals.IsEnabled && await AskForBatchAsync(batch, descriptors, approvals, clientName, progress, cancellationToken).ConfigureAwait(false) is { } refusal)
			return refusal;

		try
		{
			await WaitForTurnAsync("Waiting for another action to finish before the batch can run.", progress, cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			return CommandMcpToolResultFactory.CreateError(
				nameof(CommandRunOutcome.Canceled),
				"The call was canceled while it waited for the action before it. No command ran."
			);
		}

		CommandBatchResult result;

		try
		{
			result = progress is null
				? await runner.RunBatchAsync(batch, cancellationToken).ConfigureAwait(false)
				: await runner.RunBatchAsync(batch, progress, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			_actionGate.Release();
		}

		return CommandMcpToolResultFactory.CreateFromBatch(result, batch, descriptors, options.MaxTextBytes);
	}

	// Each command is asked about as a run_command call would ask, with the batch beside it so the host can show the whole change. One answer covers
	// the same command with the same arguments, so a batch that repeats a call asks once.
	private async ValueTask<CallToolResult?> AskForBatchAsync(
		CommandBatchRequest batch,
		CommandDescriptor[] descriptors,
		CommandMcpApprovalGate approvals,
		string clientName,
		IProgress<CommandProgress>? progress,
		CancellationToken cancellationToken
	)
	{
		HashSet<(string, string)> asked = [];

		for (int index = 0; index < descriptors.Length; index++)
		{
			JsonElement? commandArguments = batch.Runs[index].Arguments;

			if (!asked.Add((descriptors[index].Id, CommandMcpApprovalGate.GetArgumentsKey(commandArguments))))
				continue;

			CallToolResult? refusal = await AskAsync(descriptors[index], commandArguments, approvals, clientName, progress, cancellationToken, batch: batch)
				.ConfigureAwait(false);

			if (refusal is not null)
			{
				string text = ToToolResult(refusal).Text;
				return new CallToolResult { IsError = true, Content = [new TextContentBlock { Text = $"{text} No command of the batch ran." }] };
			}
		}

		return null;
	}

	private static string DescribeEntry(int index, int count) => $"Command {index + 1} of {count}";

	// The shape the schema states, read by hand as the other tools read theirs, so a fault names the entry it is in.
	private static bool TryReadBatch(
		IDictionary<string, JsonElement> arguments,
		[NotNullWhen(true)] out List<(string Id, JsonElement? Arguments)>? entries,
		out bool preview,
		out string? title,
		[NotNullWhen(false)] out string? problem
	)
	{
		entries = null;
		preview = false;
		title = null;

		if (!TryGetKnownKeys(arguments, tool: RunBatchName, allowed: ["commands", "preview", "title"], out problem))
			return false;

		if (!TryGetText(arguments, name: "title", out title, out string? invalidTitle))
		{
			problem = invalidTitle ?? "'title' must be a string.";
			return false;
		}

		if (!TryGetFlag(arguments, name: "preview", out preview, out problem))
			return false;

		// The title names a step that the user reads in a menu, so it is one short line, and a blank one names nothing.
		title = string.IsNullOrWhiteSpace(title) ? null : Cell(title, MaxBatchTitleCharacters);

		if (!arguments.TryGetValue("commands", out JsonElement commands) || commands.ValueKind != JsonValueKind.Array)
		{
			problem = "'commands' is required and must be an array of objects with 'id' and, optionally, 'arguments'.";
			return false;
		}

		int count = commands.GetArrayLength();

		if (count is 0 or > MaxBatchCommands)
		{
			problem = $"'commands' must hold from 1 to {MaxBatchCommands} commands, and this holds {count}.";
			return false;
		}

		var read = new List<(string Id, JsonElement? Arguments)>(count);

		foreach (JsonElement command in commands.EnumerateArray())
		{
			string position = DescribeEntry(read.Count, count);

			if (command.ValueKind != JsonValueKind.Object)
			{
				problem = $"{position} must be an object with 'id' and, optionally, 'arguments'.";
				return false;
			}

			var members = new Dictionary<string, JsonElement>(StringComparer.Ordinal);

			foreach (JsonProperty member in command.EnumerateObject())
				members[member.Name] = member.Value;

			if (!TryGetKnownKeys(members, tool: RunBatchName, allowed: ["id", "arguments"], out string? invalid) || !TryGetId(members, out string id, out invalid))
			{
				problem = $"{position}: {invalid}";
				return false;
			}

			// The batch outlives the call in the question to the host, so its arguments own their memory.
			JsonElement? commandArguments =
				members.TryGetValue("arguments", out JsonElement given) && given.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)
					? given.Clone()
					: null;

			read.Add((id, commandArguments));
		}

		entries = read;
		problem = null;

		return true;
	}

	private static bool TryGetFlag(IDictionary<string, JsonElement> arguments, string name, out bool flag, [NotNullWhen(false)] out string? problem)
	{
		flag = false;
		problem = null;

		if (!arguments.TryGetValue(name, out JsonElement value) || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
			return true;

		if (value.ValueKind is JsonValueKind.True or JsonValueKind.False)
		{
			flag = value.GetBoolean();
			return true;
		}

		problem = $"'{name}' must be true or false.";

		return false;
	}

	// An action can hold the turn for minutes, such as one that waits for the user to review a change, and a client that sent a progress token gives
	// up on silence, so the call that waits says so at each interval.
	private async Task WaitForTurnAsync(string notice, IProgress<CommandProgress>? progress, CancellationToken cancellationToken)
	{
		if (_actionGate.Wait(0, CancellationToken.None))
			return;

		using var stopNotices = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

		Task notices = progress is not null
			? CommandMcpProgressSender.RepeatAsync(
				progress,
				message: notice,
				interval: _noticeInterval,
				cancellationToken: stopNotices.Token
			)
			: Task.CompletedTask;

		try
		{
			await _actionGate.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			await stopNotices.CancelAsync().ConfigureAwait(false);
			await notices.ConfigureAwait(false);
		}
	}

	private Task<CommandRunResult> RunAsync(CommandRunRequest request, IProgress<CommandProgress>? progress, CancellationToken cancellationToken) =>
		progress is null ? runner.RunAsync(request, cancellationToken) : runner.RunAsync(request, progress, cancellationToken);

	// Returns the answer that ends the call when the host did not allow the command, and null when it did.
	private async ValueTask<CallToolResult?> AskAsync(
		CommandDescriptor descriptor,
		JsonElement? commandArguments,
		CommandMcpApprovalGate approvals,
		string clientName,
		IProgress<CommandProgress>? progress,
		CancellationToken cancellationToken,
		CommandMcpGrantTracker? grants = null,
		CommandBatchRequest? batch = null
	)
	{
		CommandMcpApprovalOutcome outcome;

		try
		{
			outcome = await approvals
				.RequestAsync(command: descriptor, arguments: commandArguments, clientName, progress, cancellationToken, batch)
				.ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			return CommandMcpToolResultFactory.CreateError(nameof(CommandRunOutcome.Canceled), "The call was canceled while it waited for approval.");
		}

		string id = descriptor.Id;

		switch (outcome)
		{
			case CommandMcpApprovalOutcome.Allowed:
				return null;

			case CommandMcpApprovalOutcome.AllowedOnce:
				grants?.Add(id, commandArguments);
				return null;

			case CommandMcpApprovalOutcome.Denied:
				logger.LogWarning("The host refused the agent's run of the command '{CommandId}'.", id);

				return CommandMcpToolResultFactory.CreateError(
					CommandMcpToolResultFactory.Refused,

					approvals.RefusalCooldown > TimeSpan.Zero
						? $"The user at the application did not allow the command '{id}', so it did not run. The bridge asks about it again only after {Duration(approvals.RefusalCooldown)}, so tell the user what you need instead of calling it again."
						: $"The user at the application did not allow the command '{id}', so it did not run. Calling it again asks again."
				);

			case CommandMcpApprovalOutcome.CoolingDown:
				logger.LogInformation("The agent called the command '{CommandId}' again within the refusal cooldown.", id);

				return CommandMcpToolResultFactory.CreateError(
					CommandMcpToolResultFactory.Refused,
					$"The user at the application did not allow the command '{id}' a moment ago, so the bridge did not ask again and it did not run. A call asks again after {Duration(approvals.GetCooldownRemaining(id, clientName))}."
				);

			case CommandMcpApprovalOutcome.TimedOut:
				logger.LogWarning("Nobody answered the approval of the agent's run of the command '{CommandId}' in time.", id);

				return CommandMcpToolResultFactory.CreateError(
					CommandMcpToolResultFactory.Refused,
					$"Nobody at the application answered within {Duration(approvals.Timeout)}, so the command '{id}' did not run. A later call asks again."
				);

			case CommandMcpApprovalOutcome.Canceled:
				return CommandMcpToolResultFactory.CreateError(
					nameof(CommandRunOutcome.Canceled),
					"The question was canceled before the user answered."
				);

			default:
				return CommandMcpToolResultFactory.CreateError(
					CommandMcpToolResultFactory.Refused,
					$"The application could not ask for approval, so the command '{id}' did not run. A later call asks again."
				);
		}
	}

	// A command the catalog lacks and one the rule rejects answer alike, so an agent cannot tell which ids the host hides.
	private bool TryFind(string id, [NotNullWhen(true)] out CommandDescriptor? descriptor)
	{
		if (!runner.Catalog.TryGetDescriptor(id, out descriptor))
		{
			logger.LogInformation("An agent asked for the command '{CommandId}', which the catalog does not hold.", id);
			return false;
		}

		if (!isExposed(descriptor))
		{
			logger.LogWarning("An agent asked for the command '{CommandId}', which the host does not expose.", id);
			descriptor = null;

			return false;
		}

		return true;
	}

	private CallToolResult Refuse(CommandDescriptor descriptor, string reason)
	{
		logger.LogWarning("An agent asked for the command '{CommandId}', which the agent bridge refuses: {Reason}", descriptor.Id, reason);
		return CommandMcpToolResultFactory.CreateError(CommandMcpToolResultFactory.Refused, $"The command '{descriptor.Id}' {reason}");
	}

	private static CallToolResult NotFound(string id)
	{
		return CommandMcpToolResultFactory.CreateError(
			nameof(CommandRunOutcome.NotFound),
			$"No command has the id '{id}'. Use list_commands to find an id."
		);
	}

	// The rule is asked only for a command that is not refused, and a refused command is never offered.
	private bool IsOffered(CommandDescriptor descriptor) => !IsRefused(descriptor) && isExposed(descriptor);

	// A preset hides arguments an agent can pass itself, and an interactive command needs the user, who is not there.
	private static bool IsRefused(CommandDescriptor descriptor) => descriptor.IsPreset || descriptor.Kind == CommandKind.Interactive;

	private string? RefusalReason(CommandDescriptor descriptor)
	{
		if (descriptor.PresetTargetId is { } targetId)
			return $"is a preset, which fills in the arguments of another command for a key or a menu. {PresetAdvice(targetId)}";

		return descriptor.Kind == CommandKind.Interactive
			? "is interactive, which means it needs the user at the application, so an agent cannot run it."
			: null;
	}

	// The target is named only when the agent can run it, so a refusal does not reveal an id the rule hides or an interactive command.
	private string PresetAdvice(string targetId)
	{
		return runner.Catalog.TryGetDescriptor(targetId, out CommandDescriptor? target) && IsOffered(target)
			? $"Run '{targetId}' and pass the arguments yourself."
			: "The command it fills in is not available to an agent.";
	}

	private static bool Matches(CommandDescriptor descriptor, string[] words)
	{
		if (words.Length == 0)
			return true;

		string text =
			$"{descriptor.Id} {KindName(descriptor.Kind)} {descriptor.Title} {descriptor.Category} {descriptor.Description} {string.Join(' ', descriptor.SearchAliases)}";

		return words.All(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));
	}

	private static string KindName(CommandKind kind)
	{
		return kind switch
		{
			CommandKind.Query => "query",
			CommandKind.Action => "action",
			_ => "interactive",
		};
	}

	// A cell holds no line break and no separator, so text written by a host cannot split a row or add a column.
	private static string Cell(string? text, int maxCharacters = int.MaxValue)
	{
		if (string.IsNullOrWhiteSpace(text))
			return "-";

		var cell = new StringBuilder(text.Length);
		bool isSpacePending = false;

		foreach (char character in text)
		{
			if (char.IsWhiteSpace(character))
			{
				isSpacePending = cell.Length > 0;
				continue;
			}

			if (isSpacePending)
			{
				cell.Append(' ');
				isSpacePending = false;
			}

			cell.Append(character == '|' ? '/' : character);
		}

		if (cell.Length <= maxCharacters)
			return cell.ToString();

		// A cut that lands between the halves of a surrogate pair would leave a lone half.
		int length = char.IsHighSurrogate(cell[maxCharacters - 1]) ? maxCharacters - 1 : maxCharacters;

		return $"{cell.ToString(0, length).TrimEnd()}...";
	}

	internal static string Duration(TimeSpan timeout)
	{
		double seconds = Math.Ceiling(timeout.TotalSeconds);
		return seconds == 1 ? "1 second" : $"{seconds.ToString("0", CultureInfo.InvariantCulture)} seconds";
	}

	/// <summary>
	/// Reduces the name a client gave itself to one short line, because the host shows it to the user and the client
	/// chose it.
	/// </summary>
	/// <param name="name">The name from the handshake, or <see langword="null"/> when the client sent none.</param>
	/// <returns>The name on one line, cut to a short length, or an empty string when there is none.</returns>
	internal static string SanitizeClientName(string? name) => string.IsNullOrWhiteSpace(name) ? string.Empty : Cell(name, MaxKeyEchoCharacters);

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

	// A key outside the schema is refused, because the schema says additionalProperties:false and a misspelled key would otherwise be dropped silently.
	private static bool TryGetKnownKeys(
		IDictionary<string, JsonElement> arguments,
		string tool,
		string[] allowed,
		[NotNullWhen(false)] out string? problem
	)
	{
		string[] unknown = [.. arguments.Keys.Where(key => !allowed.Contains(key, StringComparer.Ordinal))];

		if (unknown.Length == 0)
		{
			problem = null;
			return true;
		}

		string names = string.Join(", ", unknown.Take(MaxKeysEchoed).Select(key => $"'{Cell(key, MaxKeyEchoCharacters)}'"));

		if (unknown.Length > MaxKeysEchoed)
			names += $" and {unknown.Length - MaxKeysEchoed} more";

		string noun = unknown.Length == 1 ? "argument" : "arguments";

		problem = $"The tool '{tool}' has no {noun} {names}. It takes: {string.Join(", ", allowed)}.";

		return false;
	}

	private static bool TryGetId(IDictionary<string, JsonElement> arguments, out string id, out string problem)
	{
		id = string.Empty;

		if (!TryGetText(arguments, name: "id", out string? text, problem: out string? invalid))
		{
			problem = invalid!;
			return false;
		}

		if (string.IsNullOrEmpty(text))
		{
			problem = "'id' is required. Use list_commands to find an id.";
			return false;
		}

		// The id of an agent is logged and echoed only after it passes.
		if (!CommandDescriptor.IsValidId(text))
		{
			problem =
				text.Length > CommandDescriptor.MaxIdCharacters
					? $"'id' is longer than {CommandDescriptor.MaxIdCharacters} characters, the longest a command id can be."
					: "'id' holds whitespace or a control character, which no command id does. Use list_commands to find an id.";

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
