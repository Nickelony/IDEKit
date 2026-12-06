namespace Nickelony.Toolkit.FileAssociation;

/// <summary>The outcome of a request to set or clear an association, with the reason when it failed.</summary>
/// <param name="Outcome">How the request ended.</param>
/// <param name="Message">
/// A sentence that says what went wrong for <see cref="FileAssociationOutcome.Failed"/> and why the association is
/// not in effect for <see cref="FileAssociationOutcome.OverriddenByUserChoice"/>, and <see langword="null"/> for
/// every other outcome.
/// </param>
public sealed record FileAssociationResult(FileAssociationOutcome Outcome, string? Message = null)
{
	/// <summary>
	/// The identifier of the program that the user chose for the extension, for
	/// <see cref="FileAssociationOutcome.OverriddenByUserChoice"/>, and <see langword="null"/> for every other outcome.
	/// </summary>
	/// <remarks>
	/// On Windows the identifier is the programmatic identifier that the choice of the user names, such as
	/// <c>Applications\notepad.exe</c>.
	/// </remarks>
	public string? UserChoiceIdentifier { get; init; }

	/// <summary>
	/// The exception that the service caught and turned into <see cref="FileAssociationOutcome.Failed"/>, such as the
	/// registry or file failure, or the failure to start a tool; <see langword="null"/> when no exception was caught.
	/// </summary>
	/// <remarks>
	/// A tool that started and ended with an error has no exception: <see cref="Message"/> then names the tool, its
	/// outcome and its exit code.
	/// </remarks>
	public Exception? Exception { get; init; }

	/// <summary>
	/// Whether the operating system holds the requested state,
	/// which is so for <see cref="FileAssociationOutcome.Applied"/> and <see cref="FileAssociationOutcome.Unchanged"/>,
	/// and is not so for <see cref="FileAssociationOutcome.OverriddenByUserChoice"/>.
	/// </summary>
	public bool IsInEffect => Outcome is FileAssociationOutcome.Applied or FileAssociationOutcome.Unchanged;
}
