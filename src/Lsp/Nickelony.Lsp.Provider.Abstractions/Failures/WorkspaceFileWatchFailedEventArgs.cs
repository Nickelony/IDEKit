namespace Nickelony.Lsp.Provider.Abstractions;

/// <summary>Provides the data for the <c>ILanguageServerFeatureProvider.WorkspaceFileWatchFailed</c> event.</summary>
public sealed class WorkspaceFileWatchFailedEventArgs : EventArgs
{
	/// <summary>
	/// Creates the data of a workspace file watch failure event that carries <paramref name="failure"/>.
	/// </summary>
	/// <exception cref="ArgumentNullException"><paramref name="failure"/> is <see langword="null"/>.</exception>
	public WorkspaceFileWatchFailedEventArgs(WorkspaceFileWatchFailure failure)
	{
		ArgumentNullException.ThrowIfNull(failure);
		Failure = failure;
	}

	/// <summary>The workspace file watch failure that the provider reported.</summary>
	public WorkspaceFileWatchFailure Failure { get; }
}
