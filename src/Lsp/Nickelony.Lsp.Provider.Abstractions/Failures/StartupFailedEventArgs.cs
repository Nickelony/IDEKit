namespace Nickelony.Lsp.Provider.Abstractions;

/// <summary>Provides the data for the <c>ILanguageServerFeatureProvider.StartupFailed</c> event.</summary>
public sealed class StartupFailedEventArgs : EventArgs
{
	/// <summary>Creates the data of a startup failure event that carries <paramref name="failure"/>.</summary>
	/// <exception cref="ArgumentNullException"><paramref name="failure"/> is <see langword="null"/>.</exception>
	public StartupFailedEventArgs(StartupFailure failure)
	{
		ArgumentNullException.ThrowIfNull(failure);
		Failure = failure;
	}

	/// <summary>The startup failure that the provider reported.</summary>
	public StartupFailure Failure { get; }
}
