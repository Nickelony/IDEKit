using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Carries what a provider's features and collaborators share: the client, the tracked documents,
/// the disposal and the logger.
/// </summary>
/// <remarks>
/// The provider builds one context and hands it to every feature, so a feature reads no field of the provider
/// that composes it. The context also holds the helpers that several collaborators need identically: the document check
/// at the entry points, the background-task observation and the log of a best-effort failure.
/// </remarks>
internal sealed class ProviderContext(
	ILanguageServerClient? client,
	MirroredDocumentTracker documents,
	ProviderLifetime disposal,
	string providerDisplayName,
	LanguageServerFeatureProviderOptions options,
	ILogger logger,
	TimeProvider? timeProvider = null,
	IReadOnlyList<string>? documentSchemes = null,
	LineTerminatorMode lineTerminators = LineTerminatorMode.Standard
)
{
	private readonly HashSet<string> _documentSchemes = new(documentSchemes ?? ["file"], StringComparer.OrdinalIgnoreCase);

	private int _pendingBackgroundTasks;

	/// <summary>The language-server client, or <see langword="null"/> when no server is configured.</summary>
	internal ILanguageServerClient? Client { get; } = client;

	/// <summary>The tracker of the documents mirrored to the server, with the payloads cached for them.</summary>
	internal MirroredDocumentTracker Documents { get; } = documents;

	/// <summary>
	/// The characters that end a line for the server, which every line map of the provider is built in.
	/// </summary>
	internal LineTerminatorMode LineTerminatorOperations { get; } = lineTerminators;

	/// <summary>
	/// Converts the positions of a server edit to the host's line numbering, over the text of the tracked documents.
	/// </summary>
	internal ServerPositionMapper PositionMapper { get; } =
		lineTerminators == LineTerminatorMode.Standard
			? ServerPositionMapper.None
			: new ServerPositionMapper(lineTerminators, uri => documents.TryGetContent(uri, out string? content) ? content : null);

	/// <summary>The disposal of the provider; its start ends the work of every collaborator.</summary>
	internal ProviderLifetime Disposal { get; } = disposal;

	/// <summary>The provider tunables, validated by the provider before it built this context.</summary>
	internal LanguageServerFeatureProviderOptions Options { get; } = options;

	/// <summary>The logger instance supplied to the provider, or a no-op logger when none was supplied.</summary>
	internal ILogger Logger { get; } = logger;

	/// <summary>The provider display name used in log and diagnostic text.</summary>
	internal string ProviderDisplayName { get; } = providerDisplayName;

	/// <summary>
	/// The clock of the provider's timers and waits, which is the system clock unless a test supplies another one.
	/// </summary>
	internal TimeProvider TimeProvider { get; } = timeProvider ?? TimeProvider.System;

	/// <summary>
	/// The number of observed background tasks that have not finished, which is zero once the provider's detached work
	/// has settled.
	/// </summary>
	/// <remarks>
	/// A task counts from the call that observes it until its observer has finished, so a task that an observed task
	/// observes in turn is already counted when the first one ends, and the count does not reach zero between the two.
	/// A test reads this state to tell that a background effect did not happen; production code never branches on it.
	/// </remarks>
	internal int PendingBackgroundTaskCount => Volatile.Read(ref _pendingBackgroundTasks);

	/// <summary>
	/// Cuts server-supplied text to the length that one log line may carry, so a server cannot make the log grow
	/// without bound.
	/// </summary>
	/// <param name="text">
	/// A title, label, name, URI or command that the server supplied, or <see langword="null"/>.
	/// </param>
	/// <returns>
	/// The text to log; it ends with a note of the cut when the text
	/// passed <see cref="LanguageServerOutputOptions.MaxLoggedTextCharacters"/>.
	/// </returns>
	internal string? CutServerText(string? text) => TextTruncator.Truncate(text, Options.ServerOutput.MaxLoggedTextCharacters);

	/// <summary>Determines whether a document URI has a scheme the profile serves.</summary>
	/// <param name="documentUri">The document URI.</param>
	/// <returns>
	/// <see langword="true"/> when <see cref="LanguageServerProfile.DocumentSchemes"/>
	/// names the scheme; otherwise, <see langword="false"/>.
	/// </returns>
	internal bool ServesScheme(DocumentUri documentUri) => _documentSchemes.Contains(documentUri.Scheme);

	/// <summary>
	/// Determines whether a caller-supplied document URI is one the provider serves, logging the rejection
	/// when it is not.
	/// </summary>
	/// <param name="documentUri">The caller-supplied document URI.</param>
	/// <param name="operation">The operation description used in log text.</param>
	/// <returns>
	/// <see langword="true"/> when the profile serves the scheme of the URI; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// Every public entry point checks its document here, so the provider past this boundary works on the URI
	/// as it is and ignores a document whose scheme the profile does not serve.
	/// </remarks>
	internal bool AcceptsDocument(DocumentUri documentUri, string operation)
	{
		if (ServesScheme(documentUri))
			return true;

		Logger.LogDebug(
			"{DisplayName} {Operation} ignored the document '{DocumentUri}' because its scheme '{Scheme}' is not served.",
			ProviderDisplayName,
			operation,
			documentUri,
			documentUri.Scheme
		);

		return false;
	}

	/// <summary>
	/// Observes a provider-owned background task so faults are logged instead of surfacing as unobserved
	/// task exceptions.
	/// </summary>
	/// <param name="task">The background task to observe.</param>
	/// <param name="operation">The operation description used in log text.</param>
	/// <remarks>
	/// Cancellation is an expected outcome, and <see cref="BackgroundFailurePolicy"/> decides the level
	/// of any other fault, so a fault on a provider-owned background task is observed and logged unless the policy
	/// calls it expected.
	/// </remarks>
	internal void ObserveBackgroundTask(Task task, string operation)
	{
		Interlocked.Increment(ref _pendingBackgroundTasks);
		_ = ObserveAsync(task, operation);
	}

	private async Task ObserveAsync(Task observedTask, string observedOperation)
	{
		try
		{
			await TaskFaultObserver.ObserveAsync(observedTask, exception => LogBackgroundFailure(exception, observedOperation)).ConfigureAwait(false);
		}
		finally
		{
			Interlocked.Decrement(ref _pendingBackgroundTasks);
		}
	}

	private void LogBackgroundFailure(Exception exception, string operation)
	{
		if (BackgroundFailurePolicy.LevelOf(exception, Disposal) is { } level)
			Logger.Log(level, exception, "Background operation '{Operation}' failed.", operation);
	}

	/// <summary>
	/// Logs a best-effort notification failure at the level that <see cref="BackgroundFailurePolicy"/> gives it.
	/// </summary>
	/// <param name="operation">The operation description used in log text.</param>
	/// <param name="documentUri">The document the failed operation targeted.</param>
	/// <param name="exception">The failure to log.</param>
	internal void LogBestEffortFailure(string operation, DocumentUri documentUri, Exception exception)
	{
		if (BackgroundFailurePolicy.LevelOf(exception, Disposal) is not { } level)
			return;

		Logger.Log(
			level,
			exception,
			"{DisplayName} best-effort {Operation} failed for '{DocumentUri}'.",
			ProviderDisplayName,
			operation,
			documentUri
		);
	}
}
