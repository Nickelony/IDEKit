namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>Describes how the confirmation of an annotated language-server edit ended.</summary>
/// <remarks>
/// The set can grow as the applier learns another way to end a confirmation, so a <see langword="switch"/>
/// over it keeps a default branch.
/// </remarks>
public enum WorkspaceEditConfirmationOutcome
{
	/// <summary>No outcome was recorded; no apply returns it.</summary>
	Unknown = 0,

	/// <summary>No annotation of the edit asks for confirmation, so the apply asked nobody.</summary>
	NotRequired = 1,

	/// <summary>The host accepted the edit, and the apply went on.</summary>
	Accepted = 2,

	/// <summary>The host declined the edit, so the apply changed no document and no file.</summary>
	Declined = 3,

	/// <summary>
	/// An annotation of the edit asks for confirmation and the applier
	/// has no <see cref="WorkspaceEditApplierOptions.ConfirmAnnotatedEditAsync"/> hook to ask, so the apply refused
	/// the edit and changed no document and no file.
	/// </summary>
	NoHook = 4,

	/// <summary>
	/// The token was canceled before the host answered, so the apply changed no document and no file.
	/// </summary>
	Canceled = 5,
}
