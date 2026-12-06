namespace Nickelony.Lsp.Provider;

/// <summary>Converts a failure of the watching engine to the failure payload that a host receives.</summary>
internal static class FileWatchFailureConversion
{
	/// <summary>
	/// Converts a watcher failure, adding the provider's host-neutral wording, its failure code and the names of its
	/// server and language.
	/// </summary>
	/// <param name="failure">The failure that a watch supervisor reported.</param>
	/// <param name="providerDisplayName">The provider display name used in the message, and the language name.</param>
	/// <param name="serverDisplayName">The display name of the language server.</param>
	/// <returns>The failure payload of the provider.</returns>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The code of <paramref name="failure"/> is not a <see cref="FileWatchFailureCodes"/> value.
	/// </exception>
	internal static WorkspaceFileWatchFailure ToWorkspaceFileWatchFailure(
		FileWatchFailure failure,
		string providerDisplayName,
		string serverDisplayName
	)
	{
		string root = failure.RootFolderPath;

		string unavailableConsequence =
			$"{providerDisplayName} language features will continue to work for documents synchronized through this provider, but external workspace changes may not be forwarded until the watcher is available again.";

		(string code, string firstSentence, string consequence) = failure.Code switch
		{
			FileWatchFailureCodes.StartFailed => (
				ProviderFailureCodes.FileWatchStartFailed,
				$"The {providerDisplayName} workspace file watcher could not be started for the workspace root '{root}'.",
				unavailableConsequence
			),

			FileWatchFailureCodes.RecoveryFailed => (
				ProviderFailureCodes.FileWatchRecoveryFailed,
				$"The {providerDisplayName} workspace file watcher encountered an internal error and automatic recovery failed for the workspace root '{root}'.",
				unavailableConsequence
			),

			FileWatchFailureCodes.RootUnavailable => (
				ProviderFailureCodes.FileWatchRootUnavailable,
				$"The {providerDisplayName} workspace file watcher cannot watch the workspace root '{root}' because the folder does not exist.",
				$"{providerDisplayName} language features will continue to work for documents synchronized through this provider, but external workspace changes are not forwarded until the folder exists again. The provider starts the watcher again by itself then."
			),

			FileWatchFailureCodes.ReconciliationFailed => (
				ProviderFailureCodes.FileWatchReconciliationFailed,
				$"The {providerDisplayName} workspace file watcher recovered for the workspace root '{root}', but the changes made while it was unavailable could not be forwarded to the server.",
				$"{providerDisplayName} language features will continue to work for documents synchronized through this provider, but external workspace changes made during the outage may not have reached the server. The provider forwards them again with the next recovery or rescan of the root."
			),

			_ => throw new ArgumentOutOfRangeException(nameof(failure), failure.Code, "The failure code is not a known code."),
		};

		return new WorkspaceFileWatchFailure(
			code,
			message: $"{firstSentence}\n\n{consequence}",
			workspaceRootFolderPath: root,
			exception: failure.Exception
		)
		{
			ServerDisplayName = serverDisplayName,
			LanguageDisplayName = providerDisplayName,
		};
	}
}
