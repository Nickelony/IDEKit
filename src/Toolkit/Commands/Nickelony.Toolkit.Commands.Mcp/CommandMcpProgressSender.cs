using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Nickelony.Toolkit.Commands.Mcp;

/// <summary>Sends the progress of one tool call to the client that asked for it, as MCP progress notifications.</summary>
/// <remarks>
/// <para>
/// The client asks for progress by sending a progress token with the call. The sender queues each report, so the notifications leave
/// in the order the handler made them, and <see cref="DrainAsync"/> ends when the last one has left, so a tool call answers after its notifications.
/// A notification that cannot be sent, because the client went away, is dropped.
/// </para>
/// <para>
/// The protocol requires each notification to carry a higher progress value than the one before. A fraction goes out as a percentage of 100,
/// and a report whose value does not rise, such as a status line without a fraction, goes out as the next value above the last one.
/// </para>
/// </remarks>
internal sealed class CommandMcpProgressSender(McpServer server, ProgressToken token, ILogger logger, CancellationToken cancellationToken) : IProgress<CommandProgress>
{
	private const float Percent = 100;

	private readonly object _sync = new();

	private Task _tail = Task.CompletedTask;
	private float _last;

	private bool _hasSent;
	private bool _hasFraction;

	/// <summary>Queues a notification for a report.</summary>
	public void Report(CommandProgress value)
	{
		lock (_sync)
		{
			ProgressNotificationValue notification = Next(value);
			_tail = SendAsync(_tail, notification);
		}
	}

	/// <summary>Waits until every queued notification has been sent or dropped.</summary>
	internal Task DrainAsync()
	{
		lock (_sync)
			return _tail;
	}

	private ProgressNotificationValue Next(CommandProgress value)
	{
		_hasFraction |= value.Fraction is not null;

		float candidate = value.Fraction is { } fraction ? (float)(fraction * Percent) : 0;
		float progress = _hasSent && candidate <= _last ? MathF.BitIncrement(_last) : candidate;

		_hasSent = true;
		_last = progress;

		return new ProgressNotificationValue
		{
			Progress = progress,
			Total = _hasFraction ? Percent : null,
			Message = value.Message,
		};
	}

	private async Task SendAsync(Task previous, ProgressNotificationValue notification)
	{
		await previous.ConfigureAwait(false);

		try
		{
			await server.NotifyProgressAsync(token, notification, cancellationToken: cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			// The client that asked for progress is gone, or the session ended, and the answer of the call does not depend on a notification.
			logger.LogDebug(exception, "A progress notification of the agent bridge was not sent.");
		}
	}
}
