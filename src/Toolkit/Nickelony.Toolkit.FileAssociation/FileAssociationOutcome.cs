namespace Nickelony.Toolkit.FileAssociation;

/// <summary>How a request to set or clear an association ended.</summary>
/// <remarks>
/// The set can grow, so a host that switches over it keeps a default branch.
/// </remarks>
public enum FileAssociationOutcome
{
	/// <summary>No operation returns this value; a result built without an outcome reads as unknown.</summary>
	Unknown = 0,

	/// <summary>The operating system now holds the change.</summary>
	Applied = 1,

	/// <summary>The operating system already held what the request asked for, and nothing was written.</summary>
	Unchanged = 2,

	/// <summary>The platform fixes the association when the application is built, and nothing was written.</summary>
	/// <remarks>
	/// On macOS the application declares its document types in the <c>Info.plist</c> of its bundle,
	/// which <see cref="InfoPlistDocumentTypeBuilder"/> can render.
	/// </remarks>
	DeclaredAtBuildTime = 3,

	/// <summary>The platform has no file association that an application can set.</summary>
	Unsupported = 4,

	/// <summary>
	/// The operating system or a tool it relies on refused the change, and the result names the reason.
	/// </summary>
	Failed = 5,

	/// <summary>
	/// The association is registered, but the user's own choice names another program and wins, so files still open
	/// with that program.
	/// </summary>
	/// <remarks>
	/// <see cref="FileAssociationResult.UserChoiceIdentifier"/> names the program, <see cref="FileAssociationResult.Message"/>
	/// says so in a sentence, and a request with <see cref="FileAssociationRequest.ReplaceUserChoice"/> set replaces the
	/// choice.
	/// </remarks>
	OverriddenByUserChoice = 6,
}
