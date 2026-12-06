namespace Nickelony.Lsp.Provider.Abstractions;

/// <summary>
/// Publishes the capabilities of a language-server provider as one snapshot, and announces each change.
/// </summary>
/// <remarks>
/// Members added after 1.0 arrive as default interface members, so a source that the host wrote keeps compiling.
/// </remarks>
public interface ILanguageServerCapabilitiesSource
{
	/// <summary>The capabilities the provider currently advertises.</summary>
	/// <remarks>
	/// A read returns the whole snapshot, so a consumer that combines several flags never reads half of an update.
	/// Read it once per decision, and again after <see cref="CapabilitiesChanged"/>, instead of caching a flag.
	/// </remarks>
	LanguageServerFeatureProviderCapabilities Capabilities { get; }

	/// <summary>
	/// Raised when lazy startup, restart, connection loss, or a dynamic registration of the server may have changed
	/// the capabilities.
	/// </summary>
	/// <remarks>
	/// The event is raised synchronously on the thread that reports the change, possibly while the provider holds its
	/// startup lock, so a handler returns promptly and posts UI work to the thread of its view.
	/// </remarks>
	event EventHandler? CapabilitiesChanged;
}
