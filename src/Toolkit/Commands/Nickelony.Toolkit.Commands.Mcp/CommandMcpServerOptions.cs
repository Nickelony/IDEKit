namespace Nickelony.Toolkit.Commands.Mcp;

/// <summary>
/// Carries the choices of a <see cref="CommandMcpServer"/> beyond the runner and the rule that picks the commands
/// an agent reaches.
/// </summary>
public sealed record CommandMcpServerOptions
{
	private const int DefaultMaxAttachmentBytes = 3 * 1024 * 1024;

	private const int DefaultMaxTextBytes = 1024 * 1024;

	private static readonly TimeSpan s_defaultApprovalTimeout = TimeSpan.FromMinutes(2);

	private static readonly TimeSpan s_maxApprovalTimeout = TimeSpan.FromDays(1);

	private static readonly TimeSpan s_defaultRefusalCooldown = TimeSpan.FromSeconds(30);

	private static readonly TimeSpan s_maxRefusalCooldown = TimeSpan.FromDays(1);

	private static readonly TimeSpan s_defaultShutdownTimeout = TimeSpan.FromSeconds(5);

	private static readonly TimeSpan s_maxShutdownTimeout = TimeSpan.FromDays(1);

	private int? _maxAttachmentBytes = DefaultMaxAttachmentBytes;
	private int? _maxTextBytes = DefaultMaxTextBytes;

	private IReadOnlyList<CommandMcpToolDescriptor> _extraTools = [];

	private TimeSpan _approvalTimeout = s_defaultApprovalTimeout;
	private TimeSpan _refusalCooldown = s_defaultRefusalCooldown;
	private TimeSpan _shutdownTimeout = s_defaultShutdownTimeout;

	/// <summary>The options with every member at its default.</summary>
	/// <remarks>
	/// The defaults add no text of the host for the agent, set neither <see cref="ApproveAsync"/> nor
	/// <see cref="ApproveEveryRun"/>, so <see cref="CommandMcpServer.Start"/> refuses them, and they set the default bounds
	/// on an attachment, on the wait for an approval and on the stop of the server.
	/// </remarks>
	public static CommandMcpServerOptions Default { get; } = new();

	/// <summary>
	/// Text for the agent about the application, such as what a coordinate means, or <see langword="null"/> for none.
	/// </summary>
	/// <remarks>
	/// The server appends it to its own instructions about the tools, which every agent receives when it connects.
	/// </remarks>
	public string? Instructions { get; init; }

	/// <summary>The tools that the host adds to the bridge beside the built-in ones; empty by default.</summary>
	/// <exception cref="ArgumentNullException">
	/// The assigned list, or an entry of it, is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// Two entries share a name, or an entry takes the name of a built-in tool.
	/// </exception>
	/// <remarks>
	/// Each tool is listed to every agent after the built-in tools, and its handler
	/// receives a <see cref="CommandMcpToolContext"/> that runs commands through the policy of the bridge.
	/// A package such as a script runner plugs in here, so the bridge takes no dependency for it.
	/// </remarks>
	public IReadOnlyList<CommandMcpToolDescriptor> ExtraTools
	{
		get => _extraTools;
		init
		{
			ArgumentNullException.ThrowIfNull(value);

			HashSet<string> names = new(StringComparer.Ordinal);

			foreach (CommandMcpToolDescriptor tool in value)
			{
				ArgumentNullException.ThrowIfNull(tool);

				if (CommandMcpToolSet.IsBuiltInTool(tool.Name) || !names.Add(tool.Name))
					throw new ArgumentException($"The tool name '{tool.Name}' is already taken.", nameof(value));
			}

			_extraTools = [.. value];
		}
	}

	/// <summary>
	/// Asks the host whether an agent may run a command, or <see langword="null"/> to ask no question, which
	/// <see cref="CommandMcpServer.Start"/> accepts only with <see cref="ApproveEveryRun"/>.
	/// </summary>
	/// <remarks>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// The bridge asks before <c>run_command</c> or <c>query_command</c> starts a command,
	/// and never for <c>list_commands</c> or <c>describe_command</c>. <c>run_batch</c> asks about each command of the
	/// batch with the same arguments once, before the first runs, and sets <see cref="CommandMcpApprovalRequest.Batch"/>.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The callback answers with a <see cref="CommandMcpApprovalDecision"/>: deny the run,
	/// allow it once, or allow the command for the session.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The bridge calls the callback on the thread that runs the handlers of the runner,
	/// before its first <see langword="await"/>, so it can show a dialog. Without a dispatcher, a bridge thread
	/// calls it.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The callback never runs twice at once, so a question waits for an open dialog, and a callback that ignores
	/// its token keeps the turn until it returns.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The token is canceled when the wait ends, when every waiting call is canceled, and when the session ends.
	/// </description>
	/// </item>
	/// </list>
	/// The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/CommandsAgentBridgeGuide.md#ask-the-user-first">agent bridge guide</see>
	/// states the rest.
	/// </remarks>
	public Func<CommandMcpApprovalRequest, CancellationToken, Task<CommandMcpApprovalDecision>>? ApproveAsync { get; init; }

	/// <summary>
	/// Whether the bridge runs every command that the rule exposes without a question, for a host that has no user to
	/// ask; defaults to <see langword="false"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// An agent that runs commands unasked is a choice the host makes in plain sight, as it does with the rule of
	/// <see cref="CommandMcpServer.Start"/>, so <see cref="CommandMcpServer.Start"/> throws unless the host sets this
	/// member or <see cref="ApproveAsync"/>.
	/// </para>
	/// <para>
	/// <see cref="ApproveAsync"/> wins when both are set, because a host that can ask the user keeps asking.
	/// </para>
	/// </remarks>
	public bool ApproveEveryRun { get; init; }

	/// <summary>
	/// How long the bridge answers <c>Refused</c> without asking again after the user refused a command in a session;
	/// defaults to 30 seconds, and <see cref="TimeSpan.Zero"/> asks again on every call.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is negative or longer than one day.</exception>
	/// <remarks>
	/// <para>
	/// An agent that is refused tends to call again at once, and each call raised a dialog.
	/// Only a refusal starts the cooldown, for that command and that client, whichever session it comes from: a timeout or a callback that throws
	/// ends the call without one, and another command or another client is asked as before. The client is the cleaned name that it gave itself. The answer names
	/// the seconds that remain, and the server instructions tell the agent to stop and tell the user what it needs.
	/// </para>
	/// </remarks>
	public TimeSpan RefusalCooldown
	{
		get => _refusalCooldown;
		init
		{
			if (value < TimeSpan.Zero || value > s_maxRefusalCooldown)
				throw new ArgumentOutOfRangeException(nameof(value), value, "The refusal cooldown must not be negative and at most one day.");

			_refusalCooldown = value;
		}
	}

	/// <summary>
	/// How long the bridge waits for <see cref="ApproveAsync"/> to answer before it refuses the run;
	/// defaults to two minutes.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is zero, negative or longer than one day.</exception>
	/// <remarks>
	/// The wait ends at the bound even when the callback ignores its token, so a callback that never answers
	/// cannot hold a call for good.
	/// </remarks>
	public TimeSpan ApprovalTimeout
	{
		get => _approvalTimeout;
		init
		{
			if (value <= TimeSpan.Zero || value > s_maxApprovalTimeout)
				throw new ArgumentOutOfRangeException(nameof(value), value, "The approval timeout must be positive and at most one day.");

			_approvalTimeout = value;
		}
	}

	/// <summary>
	/// How long <see cref="CommandMcpServer.DisposeAsync"/> waits for the accept loop
	/// and the sessions, in all, before it gives up on a handler that is still running; defaults to five seconds.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is zero, negative or longer than one day.</exception>
	/// <remarks>
	/// A host that must exit quickly shortens it, and a host whose commands cancel slowly lengthens it.
	/// </remarks>
	public TimeSpan ShutdownTimeout
	{
		get => _shutdownTimeout;
		init
		{
			if (value <= TimeSpan.Zero || value > s_maxShutdownTimeout)
				throw new ArgumentOutOfRangeException(nameof(value), value, "The shutdown timeout must be positive and at most one day.");

			_shutdownTimeout = value;
		}
	}

	/// <summary>
	/// The most bytes one attachment of a run may hold before the bridge withholds the answer; defaults to 3 MiB,
	/// and <see langword="null"/> sets no bound.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
	/// <remarks>
	/// The bridge sends an attachment as base64,
	/// which is a third larger than the bytes, and a model service refuses an image above 5 MB of base64,
	/// so the default stays under that with room for the rest of the answer. A run that attaches more has already run,
	/// so a command that changes state has changed it. The agent tools guide describes the <c>TooLarge</c> answer:
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/CommandsAgentToolsGuide.md#what-an-agent-sees">what an agent sees</see>.
	/// </remarks>
	public int? MaxAttachmentBytes
	{
		get => _maxAttachmentBytes;
		init
		{
			if (value is <= 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(value),
					value,
					"The attachment maximum must be a positive byte count, or null for no bound."
				);
			}

			_maxAttachmentBytes = value;
		}
	}

	/// <summary>
	/// The most bytes of text one answer of a run or an extra tool may hold
	/// before the bridge withholds it; defaults to 1 MiB, and <see langword="null"/> sets no bound.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
	/// <remarks>
	/// The bound counts the UTF-8 bytes of the JSON text. An agent reads the whole answer into its context,
	/// so one that large costs the agent more than it can use, and a script that builds a text in a loop
	/// could otherwise send the client any number of megabytes. A run that answers more has already run, so a command
	/// that changes state has changed it, and the agent gets <c>TooLarge</c>, as it does for an attachment.
	/// A command that can answer much takes a filter or a page argument.
	/// </remarks>
	public int? MaxTextBytes
	{
		get => _maxTextBytes;
		init
		{
			if (value is <= 0)
				throw new ArgumentOutOfRangeException(nameof(value), value, "The text maximum must be a positive byte count, or null for no bound.");

			_maxTextBytes = value;
		}
	}
}
