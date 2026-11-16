using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Nickelony.Toolkit.Commands.Mcp;

/// <summary>
/// Sends the progress of one tool call to the client that asked for it, as MCP progress notifications.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><description>The client asks for progress by sending a progress token with the call.</description></item>
/// <item>
/// <description>
/// The sender queues each report, so the notifications leave in the order
/// the handler made them, and <see cref="DrainAsync"/> ends when the last one has left, so a tool call answers
/// after its notifications.
/// </description>
/// </item>
/// <item>
/// <description>A notification that cannot be sent, because the client went away, is dropped.</description>
/// </item>
/// <item>
/// <description>
/// The protocol requires each notification to carry a higher progress value than the one before.
/// </description>
/// </item>
/// <item>
/// <description>
/// A fraction goes out as a percentage of 100, clamped to the range from 0 to 100; a report whose value does not rise,
/// such as a status line without a fraction, goes out as the next value above the last one.
/// </description>
/// </item>
/// <item>
/// <description>
/// A report that cannot rise within 100 raises the total with it, so a notification never carries a progress
/// above its total.
/// </description>
/// </item>
/// </list>
/// </remarks>
internal sealed class CommandMcpProgressSender(McpServer server, ProgressToken token, ILogger logger, CancellationToken cancellationToken)
	: IProgress<CommandProgress>
{
	private const float Percent = 100;

	private readonly object _sync = new();

	private Task _tail = Task.CompletedTask;
	private float _last;

	private bool _hasSent;
	private bool _hasFraction;

	/// <summary>
	/// Reports a message at once and again at each interval until the token is canceled, so a client that waits
	/// keeps waiting.
	/// </summary>
	/// <param name="progress">Receives the message.</param>
	/// <param name="message">The status line to repeat.</param>
	/// <param name="interval">The time between two reports.</param>
	/// <param name="cancellationToken">A token that ends the repetition, which is how it normally ends.</param>
	/// <returns>A task that completes once the repetition has ended.</returns>
	internal static async Task RepeatAsync(
		IProgress<CommandProgress> progress,
		string message,
		TimeSpan interval,
		CancellationToken cancellationToken
	)
	{
		try
		{
			while (!cancellationToken.IsCancellationRequested)
			{
				progress.Report(new CommandProgress(null, message));
				await Task.Delay(interval, cancellationToken).ConfigureAwait(false);
			}
		}
		catch (OperationCanceledException)
		{
			// The answer arrived, or the call was canceled, which is how the notices end.
		}
	}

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

		float candidate = value.Fraction is { } fraction ? Math.Clamp((float)(fraction * Percent), 0, Percent) : 0;
		float progress = _hasSent && candidate <= _last ? MathF.BitIncrement(_last) : candidate;

		_hasSent = true;
		_last = progress;

		return new ProgressNotificationValue
		{
			Progress = progress,
			Total = _hasFraction ? MathF.Max(Percent, progress) : null,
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
