namespace Nickelony.CodeKit.LanguageFeatures.Refresh;

/// <summary>Names the features whose answers a provider asks the host to request again.</summary>
/// <remarks>
/// The flags can grow as a provider learns another feature that a server asks the host to refresh, so a host
/// that handles a refresh compares the kind with the features it serves and ignores the rest. A new member takes
/// the next bit, and no member changes its value.
/// </remarks>
[Flags]
public enum FeatureRefreshKinds
{
	/// <summary>No feature.</summary>
	None = 0,

	/// <summary>The inlay hints of the documents on show.</summary>
	InlayHints = 1,

	/// <summary>The code lenses of the documents on show.</summary>
	CodeLenses = 2,

	/// <summary>The inline values of the documents on show.</summary>
	InlineValues = 4,
}
