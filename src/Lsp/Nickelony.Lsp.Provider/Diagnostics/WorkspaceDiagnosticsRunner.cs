using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Pulls the diagnostics of the whole workspace from a server that advertises them, and hands each document's
/// report on.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The pull runs only when <see cref="LanguageServerFeatureProviderOptions.ReportWorkspaceDiagnostics"/> is set,
/// the profile has a mapping policy and the negotiated capabilities carry <c>workspaceDiagnostics</c>.
/// </description>
/// </item>
/// <item>
/// <description>
/// It starts when the provider becomes ready and again when the server asks the client to pull, and a newer pull
/// replaces the one that is running.
/// </description>
/// </item>
/// <item>
/// <description>
/// The request takes no timeout, because a server may hold it open until it has something to report, so only disposal,
/// a newer pull and the loss of the connection end it.
/// </description>
/// </item>
/// <item>
/// <description>
/// The pull is a loop, because a server that holds the request open until something changes sends no refresh,
/// so one answer would leave the list as old as the workspace was at that moment. The loop sends the next request
/// a fixed delay after each answer, on the provider's clock, and gives up after a run of failures until a refresh
/// or a new connection starts a pull.
/// </description>
/// </item>
/// <item>
/// <description>
/// The loop ends when the connection changes, because the connection that replaces
/// it starts its own. The loop is one observed background task, so it counts as pending until it ends.
/// </description>
/// </item>
/// <item>
/// <description>
/// A server that streams answers each batch in a <c>$/progress</c> notification, and the batches and the response apply
/// in the order they arrive.
/// </description>
/// </item>
/// <item>
/// <description>
/// The pull sends the result ids that the store yields, so the server can answer an unchanged
/// document without its diagnostics. What becomes of the report of a document, including one that the provider tracks,
/// is up to the source that receives it.
/// </description>
/// </item>
/// </list>
/// </remarks>
internal sealed class WorkspaceDiagnosticsRunner
{
	// The pace of vscode-languageclient: it asks again this long after each answer, and stops after this many failures in a row.
	private static readonly TimeSpan s_repullDelay = TimeSpan.FromSeconds(2);

	private const int MaxConsecutiveFailures = 5;

	private readonly ProviderContext _context;
	private readonly RequestRunner _requestRunner;
	private readonly bool _isEnabled;
	private readonly Func<IReadOnlyList<PreviousResultIdPayload>> _getPreviousResultIds;
	private readonly Action<WorkspaceDocumentDiagnosticReportPayload> _applyItem;
	private readonly object _gate = new();

	private CancellationTokenSource? _running;
	private long _runningGeneration = -1;

	/// <param name="context">The client, the tracked documents and the logger the provider shares.</param>
	/// <param name="requestRunner">The runner that sends the request without a timeout.</param>
	/// <param name="isEnabled">Whether the options and the profile ask for workspace diagnostics.</param>
	/// <param name="getPreviousResultIds">Reads the result ids of the reports that the next pull sends back.</param>
	/// <param name="applyItem">
	/// Stores and announces the report of one document, on the thread that delivers the answer.
	/// </param>
	internal WorkspaceDiagnosticsRunner(
		ProviderContext context,
		RequestRunner requestRunner,
		bool isEnabled,
		Func<IReadOnlyList<PreviousResultIdPayload>> getPreviousResultIds,
		Action<WorkspaceDocumentDiagnosticReportPayload> applyItem
	)
	{
		_context = context;
		_requestRunner = requestRunner;
		_isEnabled = isEnabled;
		_getPreviousResultIds = getPreviousResultIds;
		_applyItem = applyItem;
	}

	/// <summary>Starts a pull when the server supports it and none runs on the current connection.</summary>
	internal void EnsureStarted()
	{
		if (!CanPull(out ILanguageServerClient? client))
			return;

		lock (_gate)
		{
			if (_running is { IsCancellationRequested: false } && _runningGeneration == client.ConnectionGeneration)
				return;
		}

		Restart();
	}

	/// <summary>Replaces the running pull with a new one, when the server supports it.</summary>
	internal void Restart()
	{
		if (!CanPull(out ILanguageServerClient? client))
			return;

		var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_context.Disposal.Token);
		long connectionGeneration = client.ConnectionGeneration;

		lock (_gate)
		{
			_running?.Cancel();

			_running = cancellation;
			_runningGeneration = connectionGeneration;
		}

		_context.ObserveBackgroundTask(PullAsync(client, connectionGeneration, cancellation), "Workspace diagnostics pull");
	}

	/// <summary>Cancels the running pull.</summary>
	internal void Cancel()
	{
		lock (_gate)
		{
			_running?.Cancel();
			_running = null;
		}
	}

	private bool CanPull([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out ILanguageServerClient? client)
	{
		client = _context.Client;
		return _isEnabled && !_context.Disposal.IsDisposed && client is { NegotiatedCapabilities.SupportsWorkspaceDiagnostics: true };
	}

	private async Task PullAsync(ILanguageServerClient client, long connectionGeneration, CancellationTokenSource cancellation)
	{
		try
		{
			// A handler of a streamed batch can run after the loop ended and disposed its source, so the loop passes the token and not the source.
			CancellationToken cancellationToken = cancellation.Token;
			int failures = 0;

			while (true)
			{
				failures = await PullOnceAsync(client, cancellationToken).ConfigureAwait(false) ? 0 : failures + 1;

				// The new connection starts its own pull when it becomes ready, and a server that keeps failing is asked again by a refresh.
				if (failures >= MaxConsecutiveFailures || !CanPull(out _) || client.ConnectionGeneration != connectionGeneration)
					return;

				await Task.Delay(s_repullDelay, _context.TimeProvider, cancellationToken).ConfigureAwait(false);
			}
		}
		catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
		{
			// A newer pull or the disposal replaced this one.
		}
		finally
		{
			lock (_gate)
			{
				if (ReferenceEquals(_running, cancellation))
					_running = null;
			}

			cancellation.Dispose();
		}
	}

	/// <summary>Sends one pull and applies what the server answers.</summary>
	/// <returns><see langword="true"/> when the server answered; otherwise, <see langword="false"/>.</returns>
	private async Task<bool> PullOnceAsync(ILanguageServerClient client, CancellationToken cancellationToken)
	{
		string partialResultToken = $"workspace-diagnostics-{Guid.NewGuid():N}";

		using IDisposable subscription = client.SubscribePartialResults<WorkspaceDiagnosticReportPayload>(
			partialResultToken,
			report => ApplyReport(report, cancellationToken)
		);

		var parameters = new WorkspaceDiagnosticParams(_getPreviousResultIds()) { PartialResultToken = partialResultToken };

		(bool succeeded, WorkspaceDiagnosticReportPayload? response) = await _requestRunner
			.SendOnceAsync(
				ServerRequest.Create(LspMethodNames.WorkspaceDiagnostic, parameters, LanguageServerClientExtensions.RequestWorkspaceDiagnosticAsync),
				cancellationToken
			)
			.ConfigureAwait(false);

		if (succeeded && response is not null)
			ApplyReport(response, cancellationToken);

		return succeeded;
	}

	private void ApplyReport(WorkspaceDiagnosticReportPayload report, CancellationToken cancellationToken)
	{
		foreach (WorkspaceDocumentDiagnosticReportPayload item in report.Items ?? [])
		{
			if (cancellationToken.IsCancellationRequested || _context.Disposal.IsDisposed)
				return;

			_applyItem(item);
		}
	}
}
