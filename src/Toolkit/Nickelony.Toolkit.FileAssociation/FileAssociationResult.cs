namespace Nickelony.Toolkit.FileAssociation;

/// <summary>The outcome of a request to set or clear an association, with the reason when it failed.</summary>
/// <param name="Outcome">How the request ended.</param>
/// <param name="Detail">
/// What went wrong, or <see langword="null"/> when <paramref name="Outcome"/> is not <see cref="FileAssociationOutcome.Failed"/>.
/// </param>
public sealed record FileAssociationResult(FileAssociationOutcome Outcome, string? Detail = null)
{
	/// <summary>
	/// Whether the operating system holds the requested state, which is so for <see cref="FileAssociationOutcome.Applied"/>
	/// and <see cref="FileAssociationOutcome.Unchanged"/>.
	/// </summary>
	public bool IsInEffect => Outcome is FileAssociationOutcome.Applied or FileAssociationOutcome.Unchanged;
}
