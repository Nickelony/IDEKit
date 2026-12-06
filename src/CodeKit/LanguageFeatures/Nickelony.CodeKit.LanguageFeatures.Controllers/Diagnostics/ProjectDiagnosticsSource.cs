using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;
using Nickelony.Toolkit.AsyncCoordination.Requests;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Diagnostics;

/// <summary>
/// Produces the diagnostics of the documents of a project from a host analysis
/// that it reruns after each reported change settles, and reports the diagnostics of every document of the analysis
/// as workspace diagnostics.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The host reports each change of any document with <see cref="HandleProjectChanged"/>. The source then calls
/// the analysis hook once, on the dispatcher thread, after <see cref="ProjectDiagnosticsSourceOptions.DebounceDelay"/>.
/// </description>
/// </item>
/// <item>
/// <description>
/// A change reported while the analysis runs cancels its token and drops its result even if it completes, so the source
/// raises a result only when no change was reported after its analysis started.
/// </description>
/// </item>
/// <item>
/// <description>
/// At most one analysis runs and one waits: the source starts the next analysis only after the canceled one returned.
/// </description>
/// </item>
/// <item>
/// <description>
/// The source raises <see cref="DiagnosticsChanged"/> on the dispatcher thread, once for each document
/// whose diagnostics differ from the previous analysis. A document that had diagnostics and has none now gets
/// an empty set. An analysis that fails keeps the previous diagnostics and is logged.
/// </description>
/// </item>
/// <item>
/// <description>
/// The source also raises <see cref="WorkspaceDiagnosticsChanged"/> on the dispatcher thread,
/// once for each document whose diagnostics differ from the previous analysis, with the same empty
/// set for a document that has none now. It lists every analyzed document whose text
/// <see cref="ProjectDiagnosticsSourceHooks.ReadTextAsync"/> returns, because it does not know which ones a host has
/// open, so a host that shows both sources keys its list by URI, or leaves out the documents an editor shows by
/// returning <see langword="null"/> from the hook. A document gets a line and a character through that hook, and none
/// without it.
/// </description>
/// </item>
/// <item>
/// <description>
/// The identity policy of the host decides which URIs of the analysis result name one document: the source adds
/// up their diagnostics under the first spelling, and <see cref="GetDiagnostics"/> finds a document by any spelling
/// the policy treats as equal.
/// </description>
/// </item>
/// <item>
/// <description>
/// A change that a subscriber reports during a raise takes effect from the next analysis, and the rest of the current
/// raise still happens.
/// </description>
/// </item>
/// <item>
/// <description>
/// Create the source on the dispatcher thread, and call <see cref="HandleProjectChanged"/>
/// and <see cref="Dispose"/> from it. <see cref="GetDiagnostics"/>, <see cref="GetWorkspaceDiagnostics"/>,
/// <see cref="DisposeAsync"/> and the event subscriptions are safe from any thread.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed partial class ProjectDiagnosticsSource : IDiagnosticsSource, IWorkspaceDiagnosticsSource, IDisposable, IAsyncDisposable
{
	[LoggerMessage(
		EventId = 1052,
		EventName = "ProjectDiagnosticsAnalysisFailed",
		Level = LogLevel.Warning,
		Message = "The project diagnostics analysis failed; the previous diagnostics stay."
	)]
	private static partial void LogAnalysisFailed(ILogger logger, Exception? exception);

	[LoggerMessage(
		EventId = 1053,
		EventName = "ProjectDiagnosticsSubscriberFailed",
		Level = LogLevel.Warning,
		Message = "A project diagnostics subscriber failed; the later subscribers are still notified."
	)]
	private static partial void LogSubscriberFailed(ILogger logger, Exception? exception);

	private readonly Func<CancellationToken, Task<IReadOnlyDictionary<DocumentUri, IReadOnlyList<Diagnostic>>>> _analyzeAsync;
	private readonly Func<DocumentUri, CancellationToken, Task<string?>>? _readTextAsync;
	private readonly IUiDispatcher _dispatcher;
	private readonly DocumentUriComparer _documentUriComparer;
	private readonly ILogger _logger;
	private readonly DispatcherDebouncer _debouncer;
	private readonly RequestLifetime _lifetime = new();

	// The snapshot is replaced as a whole on the dispatcher thread and never changed afterwards, so a reader on any thread sees one analysis.
	private volatile AnalysisSnapshot _current;

	// The run whose analysis has not returned yet, and whether a start waits for it; both belong to the dispatcher thread.
	private Task? _running;
	private bool _isStartPending;

	/// <param name="hooks">The host hook that analyzes the project.</param>
	/// <param name="identityPolicy">
	/// The identity policy of the host, which decides whether two document URIs name one document.
	/// </param>
	/// <param name="dispatcher">The dispatcher whose thread runs the debounce timer, the members and the event.</param>
	/// <param name="options">The source options, or <see langword="null"/> to use the defaults.</param>
	/// <param name="logger">An optional logger for failed analyses and failed subscribers.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="identityPolicy"/> or <paramref name="dispatcher"/> is <see langword="null"/>, or the hook
	/// of <paramref name="hooks"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread of <paramref name="dispatcher"/>.
	/// </exception>
	public ProjectDiagnosticsSource(
		ProjectDiagnosticsSourceHooks hooks,
		DocumentIdentityPolicy identityPolicy,
		IUiDispatcher dispatcher,
		ProjectDiagnosticsSourceOptions? options = null,
		ILogger? logger = null
	)
	{
		ArgumentNullException.ThrowIfNull(hooks.AnalyzeAsync);
		ArgumentNullException.ThrowIfNull(identityPolicy);
		ArgumentNullException.ThrowIfNull(dispatcher);

		// The source raises its event and arms its timer on the dispatcher's thread, so creating it elsewhere is a caller error.
		dispatcher.VerifyAccess();

		ProjectDiagnosticsSourceOptions resolvedOptions = options ?? ProjectDiagnosticsSourceOptions.Default;

		_analyzeAsync = hooks.AnalyzeAsync;
		_readTextAsync = hooks.ReadTextAsync;
		_dispatcher = dispatcher;
		_documentUriComparer = identityPolicy.Comparer;
		_logger = logger ?? NullLogger.Instance;
		_debouncer = new DispatcherDebouncer(resolvedOptions.DebounceDelay, dispatcher);
		_current = AnalysisSnapshot.Empty(_documentUriComparer);
	}

	/// <inheritdoc/>
	public event EventHandler<DiagnosticsChangedEventArgs>? DiagnosticsChanged;

	/// <summary>
	/// Raised once for each analyzed document whose diagnostics changed and for which
	/// <see cref="ProjectDiagnosticsSourceHooks.ReadTextAsync"/> returned text, and with an empty set for a document that
	/// drops out of that list; a host leaves out the documents an editor shows by returning <see langword="null"/> from
	/// that hook.
	/// </summary>
	/// <remarks>
	/// The source raises the event on its dispatcher thread, after the <see cref="DiagnosticsChanged"/>
	/// events of the same analysis, and each document it names is a key of <see cref="GetWorkspaceDiagnostics"/>
	/// or has an empty set.
	/// </remarks>
	public event EventHandler<WorkspaceDiagnosticsChangedEventArgs>? WorkspaceDiagnosticsChanged;

	/// <inheritdoc/>
	/// <remarks>
	/// The set states no version, because an analysis of the project numbers no text.
	/// </remarks>
	public DiagnosticsSnapshot GetDiagnostics(DocumentUri documentUri)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		return _current.Documents.TryGetValue(documentUri, out DiagnosticsChangedEventArgs? update)
			? new DiagnosticsSnapshot(update.Diagnostics, update.Version)
			: DiagnosticsSnapshot.Empty;
	}

	/// <summary>
	/// Returns the diagnostics of every analyzed document for which
	/// <see cref="ProjectDiagnosticsSourceHooks.ReadTextAsync"/> returned text; a host leaves out the documents an
	/// editor shows by returning <see langword="null"/> from that hook.
	/// </summary>
	/// <remarks>
	/// The snapshot lists every document of the last analysis that has diagnostics
	/// and a text from the hook, open or not, and is empty
	/// without that hook. Each range counts lines and characters of the text that the hook returned.
	/// </remarks>
	public IReadOnlyDictionary<DocumentUri, IReadOnlyList<WorkspaceDiagnostic>> GetWorkspaceDiagnostics() =>
		new Dictionary<DocumentUri, IReadOnlyList<WorkspaceDiagnostic>>(_current.WorkspaceDocuments, _documentUriComparer);

	/// <summary>
	/// Reports a change of any document of the project, which supersedes the analysis in flight and restarts
	/// the debounce delay.
	/// </summary>
	/// <exception cref="InvalidOperationException">The caller is not on the source's dispatcher thread.</exception>
	/// <remarks>
	/// A call after disposal does nothing. The source has no analysis until the first call, so a host reports
	/// once when it opens the project.
	/// </remarks>
	public void HandleProjectChanged()
	{
		if (_lifetime.IsDisposed)
			return;

		_dispatcher.VerifyAccess();

		// The analysis in flight read text that the change replaced, so its token is canceled and its result is dropped.
		_lifetime.CancelAndInvalidate();
		_lifetime.AdvanceGeneration();

		_debouncer.Arm(StartAnalysis);
	}

	/// <summary>
	/// Cancels the pending and the running analysis, drops the held diagnostics, and raises nothing afterwards.
	/// </summary>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the source's dispatcher thread, and the source is not disposed yet.
	/// </exception>
	/// <remarks>
	/// The method is idempotent. A subscriber that disposes the source is the last one the source calls.
	/// The method does not wait for the analysis that is running, which stops raising at once and ends
	/// when its hook returns.
	/// </remarks>
	public void Dispose()
	{
		if (_lifetime.IsDisposed)
			return;

		_dispatcher.VerifyAccess();

		_lifetime.Dispose();
		_debouncer.Dispose();

		_isStartPending = false;
		_current = AnalysisSnapshot.Empty(_documentUriComparer);
	}

	/// <summary>
	/// Disposes the source like <see cref="Dispose"/>, then waits until the analysis that was running has returned
	/// from the host hooks, the reads of text included.
	/// </summary>
	/// <returns>
	/// A task that completes once no call of a hook is left, which a host awaits before it releases
	/// what the hooks read.
	/// </returns>
	/// <remarks>
	/// The method may be called from any thread. Off the dispatcher thread, it disposes the source through the
	/// dispatcher, which therefore has to run, and then waits for the analysis. A dispatcher that has shut down rejects the
	/// call, and the source then ends only its own work: it cancels the token of the hook and waits for the hook. A hook sees its
	/// token canceled at once, and a hook that ignores it keeps the task pending until it returns. A source that was disposed
	/// earlier waits for the call that was still running at that time, without the dispatcher.
	/// </remarks>
	public async ValueTask DisposeAsync()
	{
		Task? running;

		if (_dispatcher.CheckAccess() || _lifetime.IsDisposed)
		{
			running = DisposeAndGetRunning();
		}
		else
		{
			try
			{
				// The run in flight belongs to the dispatcher thread, so the disposal and the read of the run go through it too.
				running = await _dispatcher.InvokeAsync(DisposeAndGetRunning).ConfigureAwait(false);
			}
			catch (Exception exception) when (exception is OperationCanceledException or InvalidOperationException)
			{
				// A dispatcher that has shut down rejects the call. The lifetime is safe to end from any thread, which cancels the hook, and the run
				// is read as a source that was disposed earlier reads it.
				_lifetime.Dispose();
				running = _running;
			}
		}

		if (running is not null)
			await running.ConfigureAwait(false);
	}

	private Task? DisposeAndGetRunning()
	{
		Dispose();

		return _running;
	}

	private void StartAnalysis()
	{
		// Only the run in flight owns the host's analysis, so a canceled run that ignores its token returns before the next one starts.
		if (_running is not null)
		{
			_isStartPending = true;
			return;
		}

		StartAnalysisRun();
	}

	private void StartAnalysisRun()
	{
		// The run supersedes the outstanding one and takes its generation on the turn that calls the hook, before the host reads any text, so
		// a change reported from here on makes this run stale.
		_lifetime.CancelAndInvalidate();
		int generation = _lifetime.AdvanceGeneration();

		_running = RunAnalysisAsync(generation);
	}

	private void HandleRunEnded()
	{
		_running = null;

		if (!_isStartPending || _lifetime.IsDisposed)
			return;

		_isStartPending = false;
		StartAnalysisRun();
	}

	private async Task RunAnalysisAsync(int generation)
	{
		try
		{
			// The continuation resumes on the thread pool, so the run ends when the hook returns even if the dispatcher thread is busy or gone, and
			// awaiting the run needs no turn of that thread. The result reaches the dispatcher by a post.
			await _lifetime
				.RunAsync(
					state: _analyzeAsync,
					computeAsync: ComputeSnapshotAsync,
					apply: snapshot => _dispatcher.Post(() => PublishIfCurrent(generation, snapshot)),
					onFailure: exception => LogAnalysisFailed(_logger, exception),
					continueOnCapturedContext: false
				)
				.ConfigureAwait(false);
		}
		catch (Exception)
		{
			// The run logged a failure that belongs to it. Whatever else lands here belongs to a run that disposal or a later change ended,
			// which has no result to report, and a fire-and-forget task must not fault.
		}

		try
		{
			// The post follows the post of the result, so the dispatcher publishes a result before it starts the analysis that waited.
			_dispatcher.Post(HandleRunEnded);
		}
		catch (Exception exception) when (exception is OperationCanceledException or InvalidOperationException)
		{
			// A dispatcher that shuts down rejects the post, and the source has no work left to start on it.
		}
	}

	// The hook runs on the caller's thread, which is the dispatcher thread, so the host captures the text it needs before it moves work off the
	// thread. The validation of the result runs wherever the hook's task completes.
	private async Task<AnalysisSnapshot> ComputeSnapshotAsync(
		Func<CancellationToken, Task<IReadOnlyDictionary<DocumentUri, IReadOnlyList<Diagnostic>>>> analyzeAsync,
		CancellationToken cancellationToken
	)
	{
		IReadOnlyDictionary<DocumentUri, IReadOnlyList<Diagnostic>> result;

		try
		{
			Task<IReadOnlyDictionary<DocumentUri, IReadOnlyList<Diagnostic>>> analysis =
				analyzeAsync(cancellationToken) ?? throw new InvalidOperationException("The project analysis returned no task.");

			result = await analysis.ConfigureAwait(false) ?? throw new InvalidOperationException("The project analysis returned no result.");
		}
		catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
		{
			// Nothing asked the analysis to stop, so a cancellation from inside the host, such as a timeout, is a failed analysis.
			throw new InvalidOperationException("The project analysis was canceled without a request.", exception);
		}

		Dictionary<DocumentUri, DiagnosticsChangedEventArgs> documents = new(_documentUriComparer);

		foreach ((DocumentUri documentUri, IReadOnlyList<Diagnostic> diagnostics) in result)
		{
			// The event arguments validate the list and own a copy of it, and a document with no diagnostics is absent from the snapshot.
			var update = new DiagnosticsChangedEventArgs(documentUri, diagnostics, version: null);

			if (update.Diagnostics.Count == 0)
				continue;

			// URIs that the comparer treats as equal name one document, so their diagnostics add up under the first spelling.
			if (documents.TryGetValue(documentUri, out DiagnosticsChangedEventArgs? earlier))
				update = new DiagnosticsChangedEventArgs(earlier.DocumentUri, [.. earlier.Diagnostics, .. update.Diagnostics], version: null);

			documents[documentUri] = update;
		}

		// An analysis that completed before it was awaited continues on the dispatcher thread, and the reads must not run there.
		Dictionary<DocumentUri, IReadOnlyList<WorkspaceDiagnostic>> workspaceDocuments =
			_readTextAsync is { } readTextAsync
				? await Task.Run(() => ComputeWorkspaceDocumentsAsync(readTextAsync, documents, cancellationToken), cancellationToken).ConfigureAwait(false)
				: new(_documentUriComparer);

		return new AnalysisSnapshot(documents, workspaceDocuments);
	}

	// Each document that has diagnostics is read once, and a host that skips a document with a null text pays nothing further for it.
	private async Task<Dictionary<DocumentUri, IReadOnlyList<WorkspaceDiagnostic>>> ComputeWorkspaceDocumentsAsync(
		Func<DocumentUri, CancellationToken, Task<string?>> readTextAsync,
		Dictionary<DocumentUri, DiagnosticsChangedEventArgs> documents,
		CancellationToken cancellationToken
	)
	{
		Dictionary<DocumentUri, IReadOnlyList<WorkspaceDiagnostic>> workspaceDocuments = new(_documentUriComparer);

		foreach ((DocumentUri documentUri, DiagnosticsChangedEventArgs update) in documents)
		{
			// A hook that ignores its token returns anyway, so the run stops here and not after it read every remaining document.
			cancellationToken.ThrowIfCancellationRequested();

			if (await ReadTextAsync(readTextAsync, documentUri, cancellationToken).ConfigureAwait(false) is not { } text)
				continue;

			var lineMap = TextLineMap.Build(text);
			workspaceDocuments[documentUri] = [.. update.Diagnostics.Select(diagnostic => ToWorkspaceDiagnostic(diagnostic, lineMap))];
		}

		return workspaceDocuments;
	}

	private static async Task<string?> ReadTextAsync(
		Func<DocumentUri, CancellationToken, Task<string?>> readTextAsync,
		DocumentUri documentUri,
		CancellationToken cancellationToken
	)
	{
		try
		{
			Task<string?> read = readTextAsync(documentUri, cancellationToken) ?? throw new InvalidOperationException("The project text read returned no task.");

			return await read.ConfigureAwait(false);
		}
		catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
		{
			// Nothing asked the read to stop, so a cancellation from inside the host, such as a timeout, is a failed analysis.
			throw new InvalidOperationException("The project text read was canceled without a request.", exception);
		}
	}

	private static WorkspaceDiagnostic ToWorkspaceDiagnostic(Diagnostic diagnostic, TextLineMap lineMap)
	{
		return new WorkspaceDiagnostic(diagnostic.Severity, diagnostic.Message, lineMap.GetPositionRange(diagnostic.Range))
		{
			Source = diagnostic.Source,
			Code = diagnostic.Code,
			CodeLink = diagnostic.CodeLink,
			Tags = diagnostic.Tags,
			RelatedInformation = diagnostic.RelatedInformation,
		};
	}

	private void PublishIfCurrent(int generation, AnalysisSnapshot next)
	{
		if (!_lifetime.IsCurrent(generation))
			return;

		AnalysisSnapshot previous = _current;
		List<DiagnosticsChangedEventArgs> changes = [];

		foreach ((DocumentUri documentUri, DiagnosticsChangedEventArgs update) in next.Documents)
		{
			if (!previous.Documents.TryGetValue(documentUri, out DiagnosticsChangedEventArgs? held) || !held.Diagnostics.SequenceEqual(update.Diagnostics))
				changes.Add(update);
		}

		// A document that had diagnostics and has none now is announced with an empty set, so an editor clears its underlines.
		foreach (DocumentUri documentUri in previous.Documents.Keys)
		{
			if (!next.Documents.ContainsKey(documentUri))
				changes.Add(new DiagnosticsChangedEventArgs(documentUri, [], version: null));
		}

		_current = next;

		foreach (DiagnosticsChangedEventArgs update in changes)
			Raise(DiagnosticsChanged, update);

		RaiseWorkspaceChanges(previous, next);
	}

	private void RaiseWorkspaceChanges(AnalysisSnapshot previous, AnalysisSnapshot next)
	{
		List<WorkspaceDiagnosticsChangedEventArgs> changes = [];

		foreach ((DocumentUri documentUri, IReadOnlyList<WorkspaceDiagnostic> diagnostics) in next.WorkspaceDocuments)
		{
			if (!previous.WorkspaceDocuments.TryGetValue(documentUri, out IReadOnlyList<WorkspaceDiagnostic>? held) || !held.SequenceEqual(diagnostics))
				changes.Add(new WorkspaceDiagnosticsChangedEventArgs(documentUri, diagnostics));
		}

		// The empty set names the document by the key it was listed under, so a host removes the row it added.
		foreach (DocumentUri documentUri in previous.WorkspaceDocuments.Keys)
		{
			if (!next.WorkspaceDocuments.ContainsKey(documentUri))
				changes.Add(new WorkspaceDiagnosticsChangedEventArgs(documentUri, []));
		}

		foreach (WorkspaceDiagnosticsChangedEventArgs update in changes)
			Raise(WorkspaceDiagnosticsChanged, update);
	}

	private void Raise<TEventArgs>(EventHandler<TEventArgs>? handlers, TEventArgs update)
		where TEventArgs : EventArgs
	{
		if (handlers is null)
			return;

		foreach (Delegate handler in handlers.GetInvocationList())
		{
			// A subscriber can dispose the source, and nothing is raised after that.
			if (_lifetime.IsDisposed)
				return;

			CallbackContainment.TryRun(
				() => ((EventHandler<TEventArgs>)handler)(this, update),
				exception => LogSubscriberFailed(_logger, exception)
			);
		}
	}

	/// <summary>The diagnostics of one analysis, keyed by document, in the shape of each of the two sources.</summary>
	/// <param name="Documents">The offset diagnostics of each document that has some.</param>
	/// <param name="WorkspaceDocuments">The line and character diagnostics of each document that was read.</param>
	private sealed record AnalysisSnapshot(
		Dictionary<DocumentUri, DiagnosticsChangedEventArgs> Documents,
		Dictionary<DocumentUri, IReadOnlyList<WorkspaceDiagnostic>> WorkspaceDocuments
	)
	{
		internal static AnalysisSnapshot Empty(DocumentUriComparer comparer) => new(new(comparer), new(comparer));
	}
}
