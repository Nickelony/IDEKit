namespace Nickelony.Lsp.Provider;

/// <summary>What a parsed workspace edit is resolved against: the documents the provider tracks and the server's line numbering.</summary>
/// <param name="IsTracked">
/// Tells whether the provider tracks a document that is no file, which an edit may name only then; or <see langword="null"/> for none.
/// </param>
/// <param name="Positions">Converts the positions of an edit to the host's line numbering, or <see langword="null"/> for none.</param>
internal sealed record EditTargetPolicy(Func<DocumentUri, bool>? IsTracked, ServerPositionMapper? Positions);
