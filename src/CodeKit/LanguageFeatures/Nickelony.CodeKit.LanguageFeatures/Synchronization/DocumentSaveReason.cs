namespace Nickelony.CodeKit.LanguageFeatures.Synchronization;

/// <summary>Classifies why a host saves a document.</summary>
/// <remarks>
/// The enum can grow as a host saves a document for another reason, and an existing value keeps its meaning.
/// </remarks>
public enum DocumentSaveReason
{
	/// <summary>The user or a command asked for the save.</summary>
	Manual = 1,

	/// <summary>The host saved after a delay.</summary>
	AfterDelay = 2,

	/// <summary>The host saved because the document lost the focus.</summary>
	FocusOut = 3,
}
