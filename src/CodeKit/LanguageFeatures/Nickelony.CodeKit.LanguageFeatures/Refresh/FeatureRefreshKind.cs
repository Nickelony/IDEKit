namespace Nickelony.CodeKit.LanguageFeatures.Refresh;

/// <summary>Names the one feature whose answers a provider asks the host to request again.</summary>
/// <remarks>
/// The set can grow as a provider learns another feature that a server asks the host to refresh, so a host
/// that handles a refresh compares the kind with the features it serves and ignores the rest. A new member takes
/// the next number, and no member changes its value. No member has the value <c>0</c>, so a
/// <see langword="default"/> value names no feature, and <see cref="FeatureRefreshRequestedEventArgs"/> rejects it.
/// </remarks>
public enum FeatureRefreshKind
{
	/// <summary>The inlay hints of the documents on show.</summary>
	InlayHints = 1,

	/// <summary>The code lenses of the documents on show.</summary>
	CodeLenses = 2,

	/// <summary>The inline values of the documents on show.</summary>
	InlineValues = 3,
}
