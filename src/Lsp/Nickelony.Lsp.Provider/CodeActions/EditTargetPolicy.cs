namespace Nickelony.Lsp.Provider;

/// <summary>
/// What a parsed workspace edit is resolved against: the documents the provider tracks, the host versions
/// of them and the server's line numbering.
/// </summary>
/// <param name="IsTracked">
/// Tells whether the provider tracks a document that is no file, which an edit
/// may name only then; or <see langword="null"/> for none.
/// </param>
/// <param name="Positions">
/// Converts the positions of an edit to the host's line numbering, or <see langword="null"/> for none.
/// </param>
/// <param name="HostVersionOf">
/// Maps the server's version of a document to the host's version, or <see langword="null"/> for an edit that states
/// no host version.
/// </param>
/// <param name="AllowsResourceOperations">
/// Whether a create, rename or delete in the edit is kept; otherwise, the edit fails closed.
/// </param>
internal sealed record EditTargetPolicy(
	Func<DocumentUri, bool>? IsTracked,
	ServerPositionMapper? Positions,
	Func<DocumentUri, int, long?>? HostVersionOf = null,
	bool AllowsResourceOperations = false
);
