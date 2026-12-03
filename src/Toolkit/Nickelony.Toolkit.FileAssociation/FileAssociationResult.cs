namespace Nickelony.Toolkit.FileAssociation;

/// <summary>The outcome of a request to set or clear an association, with the reason when it failed.</summary>
/// <param name="Outcome">How the request ended.</param>
/// <param name="Message">
/// What went wrong for <see cref="FileAssociationOutcome.Failed"/>,
/// the identifier of the program the user chose for <see cref="FileAssociationOutcome.OverriddenByUserChoice"/>,
/// and <see langword="null"/> for every other outcome.
/// </param>
public sealed record FileAssociationResult(FileAssociationOutcome Outcome, string? Message = null)
{
	/// <summary>
	/// Whether the operating system holds the requested state,
	/// which is so for <see cref="FileAssociationOutcome.Applied"/> and <see cref="FileAssociationOutcome.Unchanged"/>,
	/// and is not so for <see cref="FileAssociationOutcome.OverriddenByUserChoice"/>.
	/// </summary>
	public bool IsInEffect => Outcome is FileAssociationOutcome.Applied or FileAssociationOutcome.Unchanged;
}
