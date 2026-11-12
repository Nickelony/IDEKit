using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>Pulls the diagnostics of the whole workspace from a server that advertises them, and hands each document's report on.</summary>
/// <remarks>
/// <para>
/// The pull runs only when <see cref="LanguageServerFeatureProviderOptions.ReportWorkspaceDiagnostics"/> is set, the profile has a mapping
/// policy and the negotiated capabilities carry <c>workspaceDiagnostics</c>. It starts when the provider becomes ready and again when the server
/// asks the client to pull, and a newer pull replaces the one that is running. The request takes no timeout, because a server may hold it open
/// until it has something to report, so only disposal, a newer pull and the loss of the connection end it.
/// </para>
/// <para>
/// A server that streams answers each batch in a <c>$/progress</c> notification, and the batches and the response apply in the order they arrive.
/// The pull sends the result ids that the store yields, so the server can answer an unchanged document without its diagnostics.
/// What becomes of the report of a document, including one that the provider tracks, is up to the source that receives it.
/// </para>
/// </remarks>
internal sealed class WorkspaceDiagnosticsRunner
{
	private readonly ProviderContext _context;
	private readonly RequestRunner _requestRunner;
	private readonly bool _isEnabled;
	private readonly Func<IReadOnlyList<PreviousResultIdPayload>> _previousResultIds;
	private readonly Action<WorkspaceDocumentDiagnosticReportPayload> _applyItem;
	private readonly object _gate = new();

	private CancellationTokenSource? _running;
	private long _runningGeneration = -1;

	/// <param name="context">The client, the tracked documents and the logger the provider shares.</param>
	/// <param name="requestRunner">The runner that sends the request without a timeout.</param>
	/// <param name="isEnabled">Whether the options and the profile ask for workspace diagnostics.</param>
	/// <param name="previousResultIds">Reads the result ids of the reports that the next pull sends back.</param>
	/// <param name="applyItem">Stores and announces the report of one document, on the thread that delivers the answer.</param>
	internal WorkspaceDiagnosticsRunner(
		ProviderContext context,
		RequestRunner requestRunner,
		bool isEnabled,
		Func<IReadOnlyList<PreviousResultIdPayload>> previousResultIds,
		Action<WorkspaceDocumentDiagnosticReportPayload> applyItem
	)
	{
		_context = context;
		_requestRunner = requestRunner;
		_isEnabled = isEnabled;
		_previousResultIds = previousResultIds;
		_applyItem = applyItem;
	}

	/// <summary>Starts a pull when the server supports it and none runs on the current connection.</summary>
	internal void StartIfNeeded()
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

		CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(_context.Disposal.Token);

		lock (_gate)
		{
			_running?.Cancel();

			_running = cancellation;
			_runningGeneration = client.ConnectionGeneration;
		}

		_context.ObserveBackgroundTask(PullAsync(client, cancellation), "Workspace diagnostics pull");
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

	private async Task PullAsync(ILanguageServerClient client, CancellationTokenSource cancellation)
	{
		try
		{
			string partialResultToken = $"workspace-diagnostics-{Guid.NewGuid():N}";

			using IDisposable subscription = client.SubscribePartialResults<WorkspaceDiagnosticReportPayload>(partialResultToken, report => ApplyReport(report, cancellation.Token));

			var parameters = new WorkspaceDiagnosticParams(_previousResultIds()) { PartialResultToken = partialResultToken };

			(bool succeeded, WorkspaceDiagnosticReportPayload? response) = await _requestRunner
				.SendOnceAsync(
					ServerRequest.Create(LspMethodNames.WorkspaceDiagnostic, parameters, LanguageServerClientExtensions.RequestWorkspaceDiagnosticsAsync),
					cancellation.Token
				)
				.ConfigureAwait(false);

			if (succeeded && response is not null)
				ApplyReport(response, cancellation.Token);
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
