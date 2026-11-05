using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Lsp.Provider;

/// <summary>Carries what a provider's features and collaborators share: the client, the tracked documents, the disposal and the logger.</summary>
/// <param name="client">The language-server client, or <see langword="null"/> when no server is configured.</param>
/// <param name="documents">The tracker of the documents mirrored to the server, with the payloads cached for them.</param>
/// <param name="disposal">The disposal of the provider, whose start ends the work of its collaborators.</param>
/// <param name="providerDisplayName">The provider display name used in log and diagnostic text.</param>
/// <param name="options">The provider tunables, whose path comparison decides whether two local paths identify one document.</param>
/// <param name="logger">The logger instance.</param>
/// <remarks>
/// The provider builds one context and hands it to every feature, so a feature reads no field of the provider
/// that composes it. The context also holds the helpers that several collaborators need identically: the path check at the document entry points,
/// the background-task observation and the log of a best-effort failure.
/// </remarks>
internal sealed class ProviderContext(
	ILanguageServerClient? client,
	MirroredDocumentTracker documents,
	ProviderLifetime disposal,
	string providerDisplayName,
	LanguageServerFeatureProviderOptions options,
	ILogger logger
)
{
	private int _pendingBackgroundTasks;

	/// <summary>The language-server client, or <see langword="null"/> when no server is configured.</summary>
	internal ILanguageServerClient? Client { get; } = client;

	/// <summary>The tracker of the documents mirrored to the server, with the payloads cached for them.</summary>
	internal MirroredDocumentTracker Documents { get; } = documents;

	/// <summary>The disposal of the provider; its start ends the work of every collaborator.</summary>
	internal ProviderLifetime Disposal { get; } = disposal;

	/// <summary>The provider tunables, validated by the provider before it built this context.</summary>
	internal LanguageServerFeatureProviderOptions Options { get; } = options;

	/// <summary>The logger instance supplied to the provider, or a no-op logger when none was supplied.</summary>
	internal ILogger Logger { get; } = logger;

	/// <summary>The provider display name used in log and diagnostic text.</summary>
	internal string ProviderDisplayName { get; } = providerDisplayName;

	/// <summary>
	/// The number of observed background tasks that have not finished, which is zero once the provider's detached work has settled.
	/// </summary>
	/// <remarks>
	/// A task counts from the call that observes it until its observer has finished, so a task that an observed task observes
	/// in turn is already counted when the first one ends, and the count does not reach zero between the two. A test reads this state to tell
	/// that a background effect did not happen; production code never branches on it.
	/// </remarks>
	internal int PendingBackgroundTaskCount => Volatile.Read(ref _pendingBackgroundTasks);

	/// <summary>Cuts server-supplied text to the length that one log line may carry, so a server cannot make the log grow without bound.</summary>
	/// <param name="text">A title, label, name, URI or command that the server supplied, or <see langword="null"/>.</param>
	/// <returns>
	/// The text to log; it ends with a note of the cut when the text passed <see cref="ServerOutputOptions.MaxLoggedTextCharacters"/>.
	/// </returns>
	internal string? CutServerText(string? text) => LoggedServerText.Cut(text, Options.ServerOutput.MaxLoggedTextCharacters);

	/// <summary>Tries to normalize a caller-supplied document path for one entry point, logging the rejection when the path cannot be used.</summary>
	/// <param name="filePath">The caller-supplied path.</param>
	/// <param name="operation">The operation description used in log text.</param>
	/// <param name="normalizedFilePath">Receives the normalized path when the path is usable.</param>
	/// <returns><see langword="true"/> when the path was normalized; otherwise, <see langword="false"/>.</returns>
	internal bool TryNormalizeDocumentEntryPath(string filePath, string operation, [NotNullWhen(true)] out string? normalizedFilePath)
	{
		if (LocalPath.TryNormalize(filePath, out normalizedFilePath))
			return true;

		Logger.LogDebug(
			"{DisplayName} {Operation} ignored the path '{FilePath}' because it cannot be normalized to an absolute local file path.",
			ProviderDisplayName,
			operation,
			filePath
		);

		return false;
	}

	/// <summary>Observes a provider-owned background task so faults are logged instead of surfacing as unobserved task exceptions.</summary>
	/// <param name="task">The background task to observe.</param>
	/// <param name="operation">The operation description used in log text.</param>
	/// <remarks>
	/// Cancellation is an expected outcome, and <see cref="BackgroundFailurePolicy"/> decides the level of any other fault, so a fault
	/// on a provider-owned background task is observed and logged unless the policy calls it expected.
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

	/// <summary>Logs a best-effort notification failure at the level that <see cref="BackgroundFailurePolicy"/> gives it.</summary>
	/// <param name="operation">The operation description used in log text.</param>
	/// <param name="filePath">The document path the failed operation targeted.</param>
	/// <param name="exception">The failure to log.</param>
	internal void LogBestEffortFailure(string operation, string filePath, Exception exception)
	{
		if (BackgroundFailurePolicy.LevelOf(exception, Disposal) is not { } level)
			return;

		Logger.Log(level, exception, "{DisplayName} best-effort {Operation} failed for '{FilePath}'.", ProviderDisplayName, operation, filePath);
	}
}
