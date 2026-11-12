using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Pulls the diagnostics of the whole workspace from a server that advertises them, and hands the reports of untracked documents on.
/// </summary>
/// <remarks>
/// <para>
/// The pull runs only when <see cref="LanguageServerFeatureProviderOptions.ReportWorkspaceDiagnostics"/> is set, the profile has a mapping
/// policy and the negotiated capabilities carry <c>workspaceDiagnostics</c>. It starts when the provider becomes ready and again when the server
/// asks the client to pull, and a newer pull replaces the one that is running. The request takes no timeout, because a server may hold it open
/// until it has something to report, so only disposal, a newer pull and the loss of the connection end it.
/// </para>
/// <para>
/// A server that streams answers each batch in a <c>$/progress</c> notification, and the batches and the response apply in the order they arrive.
/// The reports of a document that the provider tracks are left to the pull of that document, because its diagnostics map to offsets
/// in the tracked text. The result id of every report is kept, so the next pull can send them back and the server can answer an unchanged document
/// without its diagnostics.
/// </para>
/// </remarks>
internal sealed class WorkspaceDiagnosticsRunner
{
	private readonly ProviderContext _context;
	private readonly RequestRunner _requestRunner;
	private readonly bool _isEnabled;
	private readonly Action<DocumentUri, IReadOnlyList<DiagnosticPayload>?> _applyReport;
	private readonly object _gate = new();
	private readonly Dictionary<string, string> _resultIds = new(StringComparer.Ordinal);

	private CancellationTokenSource? _running;
	private long _runningGeneration = -1;

	/// <param name="context">The client, the tracked documents and the logger the provider shares.</param>
	/// <param name="requestRunner">The runner that sends the request without a timeout.</param>
	/// <param name="isEnabled">Whether the options and the profile ask for workspace diagnostics.</param>
	/// <param name="applyReport">Stores and announces the diagnostics a full report carries for a document that nothing tracks.</param>
	internal WorkspaceDiagnosticsRunner(
		ProviderContext context,
		RequestRunner requestRunner,
		bool isEnabled,
		Action<DocumentUri, IReadOnlyList<DiagnosticPayload>?> applyReport
	)
	{
		_context = context;
		_requestRunner = requestRunner;
		_isEnabled = isEnabled;
		_applyReport = applyReport;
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

	/// <summary>Cancels the running pull and forgets the result ids, which belong to the session that ends.</summary>
	internal void Cancel()
	{
		lock (_gate)
		{
			_running?.Cancel();
			_running = null;
			_resultIds.Clear();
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

			var parameters = new WorkspaceDiagnosticParams(CapturePreviousResultIds()) { PartialResultToken = partialResultToken };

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

	private IReadOnlyList<PreviousResultIdPayload> CapturePreviousResultIds()
	{
		lock (_gate)
			return [.. _resultIds.Select(pair => new PreviousResultIdPayload(pair.Key, pair.Value))];
	}

	private void ApplyReport(WorkspaceDiagnosticReportPayload report, CancellationToken cancellationToken)
	{
		foreach (WorkspaceDocumentDiagnosticReportPayload item in report.Items ?? [])
		{
			if (cancellationToken.IsCancellationRequested || _context.Disposal.IsDisposed)
				return;

			if (item.Uri is not { } uriText || !DocumentUri.TryParse(uriText, _context.Options.FileUriAuthority, out DocumentUri? documentUri))
				continue;

			// A tracked document has a snapshot to map offsets against, and the pull of that document reports it.
			if (_context.Documents.GetDocumentSnapshot(documentUri) is not null || !_context.AcceptsDocument(documentUri, "Workspace diagnostics"))
				continue;

			if (item.ResultId is { Length: > 0 } resultId)
			{
				lock (_gate)
					_resultIds[uriText] = resultId;
			}

			if (item.IsFull)
				_applyReport(documentUri, item.Items);
		}
	}
}
