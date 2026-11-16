using System.Diagnostics;

namespace Nickelony.Lsp.Client;

/// <summary>
/// Reads the standard error of a language-server process into the debug log and the recent-line buffer of its session.
/// </summary>
/// <remarks>
/// The session keeps the recent lines; this type only reads them and reports them when a connection failure path asks.
/// A line past <see cref="LanguageServerOutputOptions.MaxStandardErrorLineCharacters"/> ends the read and is reported
/// to the handler the caller passes.
/// </remarks>
internal sealed class StandardErrorReader
{
	private readonly ILogger _logger;
	private readonly ClientLifetime _lifetime;
	private readonly LanguageServerOutputOptions _serverOutput;

	/// <param name="context">
	/// The shared connection-collaborator context (logger, lifetime and the bounds on server output).
	/// </param>
	internal StandardErrorReader(ConnectionCollaboratorContext context)
	{
		_logger = context.Logger;
		_lifetime = context.Lifetime;
		_serverOutput = context.ServerOutput;
	}

	/// <summary>Starts reading the standard error of one session in the background.</summary>
	/// <param name="session">The configured session whose process standard error should be read.</param>
	/// <param name="limitExceeded">
	/// Receives the failure of a line that outgrows its bound, or <see langword="null"/> to log
	/// the failure only. The read has ended by then.
	/// </param>
	/// <returns>The loop task, which the session keeps for orderly shutdown.</returns>
	internal Task Start(ConnectionSession session, Action<ServerOutputLimitException>? limitExceeded = null) =>
		Task.Run(() => ReadStandardErrorLoopAsync(session, limitExceeded), CancellationToken.None);

	/// <summary>
	/// Logs recent standard-error context for one session when a connection failure path needs more diagnostics.
	/// </summary>
	/// <param name="session">The session whose recent standard error should be reported.</param>
	/// <param name="context">The failure context label.</param>
	internal void LogRecentContext(ConnectionSession? session, string context)
	{
		string? recentStandardError = session?.GetRecentStandardErrorSummary();

		if (string.IsNullOrWhiteSpace(recentStandardError))
			return;

		_logger.LogWarning("{Context} recent language server stderr: {RecentStandardError}", context, recentStandardError);
	}

	/// <summary>Reads standard-error output from the language-server process and logs non-empty lines.</summary>
	/// <param name="session">The connection session whose process standard error should be read.</param>
	/// <param name="limitExceeded">
	/// Receives the failure of a line that outgrows its bound, or <see langword="null"/> to log it only.
	/// </param>
	private async Task ReadStandardErrorLoopAsync(ConnectionSession session, Action<ServerOutputLimitException>? limitExceeded)
	{
		try
		{
			Process? process = session.Process;

			if (process is null)
				return;

			var lines = new BoundedLineReader(process.StandardError, _serverOutput.MaxStandardErrorLineCharacters);

			// Read to end-of-stream instead of checking HasExited between reads: when the process exits with lines
			// still buffered in the pipe, those lines are the crash diagnostics the ring exists for. The loop stays
			// bounded by the lifetime token when a grandchild keeps the inherited error handle open.
			while (!_lifetime.IsDisposed)
			{
				string? line = await lines.ReadLineAsync(_lifetime.Token).ConfigureAwait(false);

				if (line is null)
					break;

				if (!string.IsNullOrWhiteSpace(line))
				{
					session.RecordStandardErrorLine(line);
					_logger.LogDebug("[LS stderr] {Line}", LoggedServerText.Cut(line, _serverOutput.MaxLoggedTextCharacters));
				}
			}
		}
		catch (OperationCanceledException) { }
		catch (ServerOutputLimitException exception) when (limitExceeded is not null)
		{
			limitExceeded(exception);
		}
		catch (Exception exception)
		{
			_logger.LogDebug(exception, "Language server stderr read loop failed.");
		}
	}
}
