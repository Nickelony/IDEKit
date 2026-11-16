using System.Text.Json;
using Lua;
using Lua.Standard;

namespace Nickelony.Toolkit.Commands.Mcp.Lua;

/// <summary>
/// Creates the <c>run_script</c> tool, which lets an agent batch many commands of the application in one call
/// with a Lua script.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The script sees one global table, <c>commands</c>, with a function for each command the agent can reach,
/// keyed by its id: <c>commands["rooms.list"]({ level = 1 })</c> runs the command through the runner and the policy
/// of the bridge and returns the answer as a Lua value.
/// </description>
/// </item>
/// <item>
/// <description>
/// A command that fails raises a Lua error whose text starts with its outcome, which <c>pcall</c> catches, so a script
/// that does not catch it ends at the first failure.
/// </description>
/// </item>
/// <item>
/// <description>The script returns its result with <c>return</c>, which the tool sends as JSON.</description>
/// </item>
/// <item>
/// <description>
/// The interpreter opens the basic, string, table,
/// math and bit libraries only, and removes <c>print</c>, <c>dofile</c>, <c>loadfile</c>,
/// <c>require</c> and <c>collectgarbage</c>. A script reaches no file, no process and no clock
/// except through a command.
/// </description>
/// </item>
/// <item>
/// <description>
/// The tool changes no command: each call of a script is a run that raises <see cref="CommandRunner.Ran"/>,
/// and the approval of the user and the turn of the actions apply to each run as they do to a <c>run_command</c> call.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="LuaScriptToolOptions"/> bounds a script: the time, the commands it calls, the growth of the heap
/// and the JSON it sends. The time ends it inside the interpreter and inside the pattern functions, and the library
/// functions that build a string (<c>string.rep</c>, <c>table.concat</c> and <c>string.gsub</c>) refuse a result
/// above a fraction of the memory bound, so no single library call runs for long or allocates without a bound.
/// A command that ignores its token is the one call the tool cannot cut short.
/// </description>
/// </item>
/// </list>
/// </remarks>
public static class LuaScriptToolFactory
{
	/// <summary>The name of the tool that <see cref="Create"/> returns, which an agent calls.</summary>
	public static string ToolName { get; } = "run_script";

	private const string Description =
		"Runs a Lua script that calls the commands of this application, so many commands take one call. Each command is a function in the global table "
		+ "'commands', keyed by its id: commands[\"rooms.list\"]({ level = 1 }) returns the answer as a Lua value, and a failure raises an error that starts with "
		+ "its outcome, which pcall catches. Read the arguments of a command with describe_command first. The script returns its result with 'return', "
		+ "and the tool sends it as JSON. The script has the basic, string, table, math and bit libraries and nothing else: no files and no print. "
		+ "A command runs under the same rules as in run_command, so the person may be asked to approve it and actions run one at a time. "
		+ "A script has a time limit, a limit on the commands it calls, and a limit on the memory it grows and the JSON it sends.";

	private const string InputSchema = """
		{"type":"object","properties":{"script":{"type":"string","description":"The Lua source of the script."}},"required":["script"],"additionalProperties":false}
		""";

	/// <summary>Creates the tool for <see cref="CommandMcpServerOptions.ExtraTools"/>.</summary>
	/// <param name="options">
	/// The bounds of a script, or <see langword="null"/> for <see cref="LuaScriptToolOptions.Default"/>.
	/// </param>
	/// <returns>The descriptor of the <c>run_script</c> tool.</returns>
	public static CommandMcpToolDescriptor Create(LuaScriptToolOptions? options = null)
	{
		LuaScriptToolOptions bounds = options ?? LuaScriptToolOptions.Default;

		using var schema = JsonDocument.Parse(InputSchema);

		return new CommandMcpToolDescriptor(
			name: ToolName,
			Description,
			inputSchema: schema.RootElement,
			callAsync: (request, cancellationToken) => RunAsync(request, bounds, cancellationToken)
		);
	}

	private static async Task<CommandMcpToolResult> RunAsync(
		CommandMcpToolRequest request,
		LuaScriptToolOptions options,
		CancellationToken cancellationToken
	)
	{
		if (!request.Arguments.TryGetProperty("script", out JsonElement script) || script.ValueKind != JsonValueKind.String)
			return Error("InvalidArguments", "'script' is required and must be a string.");

		using var run = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		using var timer = new LuaScriptTimer(options.Timeout, run);

		var state = LuaState.Create();
		LuaMemoryWatcher? watcher = null;

		try
		{
			watcher = Open(state, request, options, run, timer);

			LuaValue[] results = await state.DoStringAsync(script.GetString() ?? string.Empty, "script", run.Token).ConfigureAwait(false);

			return new CommandMcpToolResult(Format(results, options.MaxJsonBytes, run.Token));
		}
		catch (Exception exception) when (run.IsCancellationRequested)
		{
			_ = exception;

			if (cancellationToken.IsCancellationRequested)
				return Error("Canceled", "The call was canceled while the script ran.");

			return watcher is { IsTripped: true }
				? Error(
					"Failed",
					$"The script grew the memory of the application by more than {options.MaxMemoryBytes / 1048576.0:0.##} MiB, so the tool canceled it."
				)
				: Error("Failed", $"The script ran longer than {options.Timeout.TotalSeconds:0.##} seconds, so the tool canceled it.");
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			return Error("ScriptError", exception.Message);
		}
	}

	// A script gets the pure libraries and the bindings of the commands, and nothing that reaches the machine. The library functions that build a
	// string of any size are replaced, and the watcher ends a script that outgrows the memory bound.
	private static LuaMemoryWatcher Open(
		LuaState state,
		CommandMcpToolRequest request,
		LuaScriptToolOptions options,
		CancellationTokenSource run,
		LuaScriptTimer timer
	)
	{
		CancellationToken cancellationToken = run.Token;

		state.OpenBasicLibrary();
		state.OpenStringLibrary();
		state.OpenTableLibrary();
		state.OpenMathLibrary();
		state.OpenBitwiseLibrary();

		LuaLimitsInstaller.Install(state, options.MaxMemoryBytes);
		LuaPatternInstaller.Install(state, LuaLimitsInstaller.MaxStringCharacters(options.MaxMemoryBytes));

		foreach (string unsafeName in new[] { "print", "dofile", "loadfile", "require", "collectgarbage" })
			state.Environment[new LuaValue(unsafeName)] = LuaValue.Nil;

		var commands = new LuaTable();
		int calls = 0;

		foreach (CommandDescriptor descriptor in request.GetCommands())
		{
			string id = descriptor.Id;

			commands[new LuaValue(id)] = new LuaValue(
				new LuaFunction(
					id,

					async (context, token) =>
					{
						if (Interlocked.Increment(ref calls) > options.MaxCommandCount)
							throw Raise(context.State, $"A script may call at most {options.MaxCommandCount} commands.");

						JsonElement? arguments = null;

						if (context.ArgumentCount > 0 && context.GetArgument(0).Type != LuaValueType.Nil)
						{
							try
							{
								arguments = LuaJson.ToElement(context.GetArgument(0), options.MaxJsonBytes, token);
							}
							catch (InvalidOperationException exception)
							{
								throw Raise(context.State, $"InvalidArguments: {exception.Message}");
							}
						}

						using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, cancellationToken);

						// The wait for the user is not the time of the script, so the question is asked with the timer paused and the run follows.
						timer.Pause();

						CommandMcpToolResult? refusal;

						try
						{
							refusal = await request.EnsureApprovedAsync(id, arguments, linked.Token).ConfigureAwait(false);
						}
						finally
						{
							timer.Resume();
						}

						if (refusal is not null)
							throw Raise(context.State, refusal.Text);

						CommandMcpToolResult result = await request.RunCommandAsync(id, arguments, linked.Token).ConfigureAwait(false);

						if (result.IsError)
							throw Raise(context.State, result.Text);

						return context.Return(LuaJson.FromText(result.Text));
					}
				)
			);
		}

		state.Environment[new LuaValue("commands")] = new LuaValue(commands);

		return LuaMemoryWatcher.Attach(state, options.MaxMemoryBytes, run);
	}

	private static LuaRuntimeException Raise(LuaState state, string message) => new(state, new LuaValue(message), 0);

	// No value is "Completed.", as a command without data answers, one value is its JSON, and several are a JSON array.
	private static string Format(LuaValue[] results, int maxJsonBytes, CancellationToken cancellationToken)
	{
		if (results.Length == 0)
			return "Completed.";

		if (results.Length == 1)
			return LuaJson.ToText(results[0], maxJsonBytes, cancellationToken);

		var table = new LuaTable();

		for (int index = 0; index < results.Length; index++)
			table[new LuaValue((double)(index + 1))] = results[index];

		return LuaJson.ToText(new LuaValue(table), maxJsonBytes, cancellationToken);
	}

	private static CommandMcpToolResult Error(string label, string message) => new($"{label}: {message}", IsError: true);
}
