namespace Nickelony.CodeKit.LanguageFeatures.Refresh;

/// <summary>Tells a host that the answers of a feature are stale, so the host requests them again.</summary>
/// <remarks>
/// <para>
/// A provider implements this contract beside the provider of the feature when its answers can change without an edit
/// of the document, as a language server's do when the project around the document changes. A controller that finds
/// the contract on its provider requests again when the event names its feature.
/// </para>
/// <para>
/// The event is raised on a thread of the provider's choosing, so a handler marshals to the thread of its view
/// and returns quickly.
/// </para>
/// </remarks>
public interface IFeatureRefreshSource
{
	/// <summary>Raised when the provider asks the host to request the answers of a feature again.</summary>
	event EventHandler<FeatureRefreshRequestedEventArgs>? FeatureRefreshRequested;
}
