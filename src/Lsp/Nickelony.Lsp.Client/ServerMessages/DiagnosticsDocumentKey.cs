using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Lsp.Client;

/// <summary>
/// Identifies one document for diagnostics coalescing together with the identity rule that applies to it.
/// </summary>
/// <param name="Document">
/// The document the payload URI names, or <see langword="null"/> when the text is no URI a <see cref="DocumentUri"/>
/// can name.
/// </param>
/// <param name="Text">The raw URI text of the payload, which identifies a payload that names no document.</param>
/// <remarks>
/// The identity and its comparer are shared by the pending-diagnostics coalescing of the server-message dispatcher,
/// the diagnostics coalescer and each subscriber's pending-payload dictionary, so they coalesce the same logical
/// document the same way. Carrying the key itself, rather than only its text, lets each subscriber apply
/// the same identity as the dispatcher and the coalescer, so two case variants of one path on a case-insensitive host
/// cannot occupy two subscriber entries.
/// </remarks>
internal readonly record struct DiagnosticsDocumentKey(DocumentUri? Document, string Text)
{
	/// <summary>
	/// Creates the comparer that applies the identity rule of the policy to a document: the case rule of its volume
	/// for a <c>file</c> URI, and the text of the URI for any other scheme. A payload that names no document compares
	/// by its exact text.
	/// </summary>
	/// <param name="identity">The policy that decides whether two URIs identify one document.</param>
	/// <returns>The comparer that every collection keyed by document shares.</returns>
	/// <remarks>
	/// A non-file URI names an opaque document, so case-only differences are significant there even on a host
	/// whose file system is case-insensitive; applying the local-path identity to it would merge two
	/// distinct documents.
	/// </remarks>
	internal static IEqualityComparer<DiagnosticsDocumentKey> CreateComparer(DocumentIdentityPolicy identity) =>
		new DiagnosticsDocumentKeyComparer(identity.Comparer);

	/// <summary>
	/// Builds the identity for one payload URI: a URI that a <see cref="DocumentUri"/> can name keeps that document,
	/// and any other text keeps its raw text and compares ordinally.
	/// </summary>
	/// <param name="uri">The payload URI.</param>
	/// <returns>The document identity together with the rule that applies to it.</returns>
	/// <remarks>
	/// Identity comparison happens in the comparer from <see cref="CreateComparer"/>, so the key itself stays
	/// free of case-folding work. A remote authority becomes a UNC path here because the key only identifies a document
	/// and never opens it.
	/// </remarks>
	internal static DiagnosticsDocumentKey FromUri(string uri) =>
		DocumentUri.TryParse(uri, FileUriAuthorityPolicy.AllowRemote, out DocumentUri? document) ? new(document, uri) : new(null, uri);

	private sealed class DiagnosticsDocumentKeyComparer(DocumentUriComparer documentComparer) : IEqualityComparer<DiagnosticsDocumentKey>
	{
		/// <inheritdoc/>
		public bool Equals(DiagnosticsDocumentKey left, DiagnosticsDocumentKey right)
		{
			if (left.Document is { } leftDocument)
				return right.Document is { } rightDocument && documentComparer.Equals(leftDocument, rightDocument);

			return right.Document is null && string.Equals(left.Text, right.Text, StringComparison.Ordinal);
		}

		/// <inheritdoc/>
		public int GetHashCode(DiagnosticsDocumentKey key) =>
			key.Document is { } document ? documentComparer.GetHashCode(document) : StringComparer.Ordinal.GetHashCode(key.Text);
	}
}
