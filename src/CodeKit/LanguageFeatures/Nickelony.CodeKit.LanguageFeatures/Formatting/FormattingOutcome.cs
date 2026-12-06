namespace Nickelony.CodeKit.LanguageFeatures.Formatting;

/// <summary>How a provider-backed document formatting ended.</summary>
/// <remarks>
/// The enum can grow as a formatting run learns another way to end, so a host that switches over it keeps a default
/// branch.
/// </remarks>
public enum FormattingOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>The provider's edits were applied to the editor's document.</summary>
	Applied = 1,

	/// <summary>
	/// The provider declined, returned no edits for the document, or returned edits that change nothing.
	/// </summary>
	NothingToApply = 2,

	/// <summary>
	/// The document changed while the provider was working, so its edits do not fit the new text and none were applied.
	/// </summary>
	Stale = 3,

	/// <summary>
	/// The provider's edits could not be applied together, because one lies outside the document or two conflict,
	/// so none were applied.
	/// </summary>
	Rejected = 4,

	/// <summary>The caller's token was canceled before the edits were applied, so none were applied.</summary>
	Canceled = 5,
}
