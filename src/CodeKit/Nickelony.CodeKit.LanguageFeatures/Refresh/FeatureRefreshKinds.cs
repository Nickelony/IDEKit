namespace Nickelony.CodeKit.LanguageFeatures.Refresh;

/// <summary>Names the features whose answers a provider asks the host to request again.</summary>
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
