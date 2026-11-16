namespace Nickelony.Lsp.Provider;

/// <summary>
/// What the mapping of a diagnostic's related locations needs from the provider: how a location URI is read
/// and how its range is counted.
/// </summary>
/// <param name="Authority">What a location URI with a remote authority becomes.</param>
/// <param name="Positions">Converts the ranges of the locations from the server's line numbering to the host's.</param>
/// <param name="Comparer">Tells whether a location names the document of the diagnostic.</param>
internal sealed record RelatedInformationContext(FileUriAuthorityPolicy Authority, ServerPositionMapper Positions, DocumentUriComparer Comparer)
{
	/// <summary>
	/// The context of a host that reads a local file URI only, counts lines like the server and compares documents
	/// by the default identity.
	/// </summary>
	internal static RelatedInformationContext Default { get; } =
		new(FileUriAuthorityPolicy.LocalOnly, ServerPositionMapper.None, new DocumentIdentityPolicy().Comparer);
}
