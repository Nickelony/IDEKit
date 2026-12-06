namespace Nickelony.CodeKit.LanguageFeatures.Synchronization;

/// <summary>Classifies why a host saves a document.</summary>
/// <remarks>
/// The enum can grow as the library names another reason for a save, so a target that switches over it keeps a default
/// branch.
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
