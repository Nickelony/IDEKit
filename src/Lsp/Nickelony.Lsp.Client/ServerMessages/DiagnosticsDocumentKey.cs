using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Lsp.Client;

/// <summary>Identifies one document for diagnostics coalescing together with the identity rule that applies to it.</summary>
/// <param name="IsLocalPath"><see langword="true"/> when <paramref name="Value"/> is a normalized local path rather than an opaque URI.</param>
/// <param name="Value">The normalized local path for a file URI, or the raw URI text otherwise.</param>
/// <remarks>
/// The identity and its comparer are shared by the pending-diagnostics coalescing of the server-message dispatcher,
/// the diagnostics coalescer and each subscriber's pending-payload dictionary, so they coalesce the same logical document
/// the same way. Carrying the key itself, rather than only its <see cref="Value"/>, lets each subscriber apply the same identity as the dispatcher
/// and the coalescer, so two case variants of one path on a case-insensitive host cannot occupy two subscriber entries.
/// </remarks>
internal readonly record struct DiagnosticsDocumentKey(bool IsLocalPath, string Value)
{
	/// <summary>
	/// Creates the comparer that applies the identity rule matching the key kind: the given path comparison for a normalized local path,
	/// and ordinal comparison for any other URI.
	/// </summary>
	/// <param name="pathComparison">The comparison that decides whether two local paths identify one document.</param>
	/// <returns>The comparer that every collection keyed by document shares.</returns>
	/// <remarks>
	/// A non-file URI names an opaque document, so case-only differences are significant there even on a host whose file system is case-insensitive;
	/// applying the local-path identity to it would merge two distinct documents.
	/// </remarks>
	internal static IEqualityComparer<DiagnosticsDocumentKey> CreateComparer(LocalPathComparisonPolicy pathComparison) =>
		new DiagnosticsDocumentKeyComparer(pathComparison.Comparer);

	/// <summary>
	/// Builds the identity for one payload URI: a local file URI collapses to its normalized local path and keeps the local-path identity,
	/// while any other URI keeps its raw text and compares ordinally.
	/// </summary>
	/// <param name="uri">The payload URI.</param>
	/// <returns>The document identity together with the rule that applies to it.</returns>
	/// <remarks>
	/// Identity comparison happens in the comparer from <see cref="CreateComparer"/>, so the key itself stays free of case-folding work.
	/// A remote authority becomes a UNC path here because the key only identifies a document and never opens it.
	/// </remarks>
	internal static DiagnosticsDocumentKey FromUri(string uri) =>
		FileUriConversion.TryGetPath(uri, FileUriAuthorityPolicy.AllowRemote, out string filePath) ? new(true, filePath) : new(false, uri);

	private sealed class DiagnosticsDocumentKeyComparer(StringComparer pathComparer) : IEqualityComparer<DiagnosticsDocumentKey>
	{
		/// <inheritdoc/>
		public bool Equals(DiagnosticsDocumentKey left, DiagnosticsDocumentKey right)
		{
			return left.IsLocalPath == right.IsLocalPath
				&& (
					left.IsLocalPath ? pathComparer.Equals(left.Value, right.Value) : string.Equals(left.Value, right.Value, StringComparison.Ordinal)
				);
		}

		/// <inheritdoc/>
		public int GetHashCode(DiagnosticsDocumentKey key)
		{
			return HashCode.Combine(
				key.IsLocalPath,
				key.IsLocalPath ? pathComparer.GetHashCode(key.Value) : StringComparer.Ordinal.GetHashCode(key.Value)
			);
		}
	}
}
