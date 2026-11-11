using Nickelony.CodeKit.LanguageFeatures.Navigation;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Identifiers;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Navigation;

/// <summary>Resolves a definition navigation target from the shared provider contracts.</summary>
/// <remarks>
/// The resolver owns the host-independent policy: when a lookup resolves to no navigation,
/// and whether the location applies to the document the request was resolved from, which a location names by no URI or by the request's own URI.
/// A callback is the host's call into its provider, typically <see cref="IDefinitionProvider.GetDefinitionAsync"/>. No method touches host state,
/// so all may be called from any thread. The host applies <see cref="DefinitionNavigationTarget.DocumentStart"/> and owns opening another document
/// for a cross-document target.
/// </remarks>
public static class DefinitionResolver
{
	/// <summary>Resolves the definition of the supplied symbol name through an asynchronous definition resolver.</summary>
	/// <param name="definitionResolverAsync">The callback that resolves definition locations asynchronously.</param>
	/// <param name="documentUri">The URI of the document the snapshot belongs to.</param>
	/// <param name="snapshot">The document snapshot that provides the provider's document context.</param>
	/// <param name="symbolName">
	/// The symbol name to resolve; a <see langword="null"/>, empty, or whitespace-only name reports no navigation before the resolver is called.
	/// </param>
	/// <param name="discriminator">The optional language-specific discriminator that disambiguates the symbol's definition.</param>
	/// <param name="documentUriComparer">
	/// Decides whether a location names <paramref name="documentUri"/>, or <see langword="null"/> to use the comparer
	/// of the default <see cref="DocumentIdentityPolicy"/>. A host passes the <see cref="DocumentIdentityPolicy.Comparer"/> of its own policy.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the resolver request.</param>
	/// <returns>
	/// The resolved navigation target, or <see langword="null"/> when the name is blank or the resolver resolves no applicable location.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="definitionResolverAsync"/>, <paramref name="documentUri"/>, or <paramref name="snapshot"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="OperationCanceledException">The operation was canceled.</exception>
	/// <remarks>
	/// The request carries no symbol offset, because the caller names the symbol without a position in the document.
	/// </remarks>
	public static async Task<DefinitionNavigationTarget?> ResolveFromSymbolAsync(
		Func<DefinitionRequest, CancellationToken, Task<DefinitionLocation?>> definitionResolverAsync,
		DocumentUri documentUri,
		ITextSnapshot snapshot,
		string? symbolName,
		DefinitionDiscriminator? discriminator = null,
		IEqualityComparer<DocumentUri>? documentUriComparer = null,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(definitionResolverAsync);
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(snapshot);

		cancellationToken.ThrowIfCancellationRequested();

		if (string.IsNullOrWhiteSpace(symbolName))
			return null;

		DefinitionLocation? location = await definitionResolverAsync(
				new DefinitionRequest(documentUri, documentText: GetSnapshotText(snapshot), symbolName, discriminator),
				cancellationToken
			)
			.ConfigureAwait(false);

		return CreateTarget(snapshot, location, requestDocumentUri: documentUri, documentUriComparer);
	}

	/// <summary>Resolves the definition of the symbol at an offset through an asynchronous definition resolver.</summary>
	/// <param name="definitionResolverAsync">
	/// The callback that resolves definition locations asynchronously, typically <see cref="IDefinitionProvider.GetDefinitionAsync"/>.
	/// </param>
	/// <param name="documentUri">The URI of the document the snapshot belongs to.</param>
	/// <param name="snapshot">The document snapshot the offset addresses.</param>
	/// <param name="offset">
	/// The zero-based offset into <paramref name="snapshot"/> to resolve, including the offset at the end of the document.
	/// </param>
	/// <param name="documentUriComparer">
	/// Decides whether a location names <paramref name="documentUri"/>, or <see langword="null"/> to use the comparer
	/// of the default <see cref="DocumentIdentityPolicy"/>. A host passes the <see cref="DocumentIdentityPolicy.Comparer"/> of its own policy.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the resolver request.</param>
	/// <returns>
	/// The resolved navigation target, or <see langword="null"/> when the offset is outside the snapshot or the resolver resolves
	/// no applicable location.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="definitionResolverAsync"/>, <paramref name="documentUri"/>, or <paramref name="snapshot"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="OperationCanceledException">The operation was canceled.</exception>
	/// <remarks>
	/// The request carries the identifier that contains the offset, or the one that ends at it, and the offset itself, so a provider that resolves
	/// by name and one that resolves by position, such as a language server, both answer it. The name is empty where no identifier is there.
	/// </remarks>
	public static async Task<DefinitionNavigationTarget?> ResolveAtOffsetAsync(
		Func<DefinitionRequest, CancellationToken, Task<DefinitionLocation?>> definitionResolverAsync,
		DocumentUri documentUri,
		ITextSnapshot snapshot,
		int offset,
		IEqualityComparer<DocumentUri>? documentUriComparer = null,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(definitionResolverAsync);
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(snapshot);

		cancellationToken.ThrowIfCancellationRequested();

		if (!IsOffsetInSnapshot(snapshot, offset))
			return null;

		DefinitionLocation? location = await definitionResolverAsync(CreateOffsetRequest(documentUri, snapshot, offset), cancellationToken)
			.ConfigureAwait(false);

		return CreateTarget(snapshot, location, requestDocumentUri: documentUri, documentUriComparer);
	}

	/// <summary>Resolves every location of the symbol at an offset through an asynchronous resolver that answers a list.</summary>
	/// <param name="locationsResolverAsync">
	/// The callback that resolves the locations asynchronously, typically <see cref="IImplementationProvider.GetImplementationsAsync"/>.
	/// </param>
	/// <param name="documentUri">The URI of the document the snapshot belongs to.</param>
	/// <param name="snapshot">The document snapshot the offset addresses.</param>
	/// <param name="offset">
	/// The zero-based offset into <paramref name="snapshot"/> to resolve, including the offset at the end of the document.
	/// </param>
	/// <param name="documentUriComparer">
	/// Decides whether a location names <paramref name="documentUri"/>, or <see langword="null"/> to use the comparer
	/// of the default <see cref="DocumentIdentityPolicy"/>. A host passes the <see cref="DocumentIdentityPolicy.Comparer"/> of its own policy.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the resolver request.</param>
	/// <returns>
	/// One target for each applicable location, in the resolver's order, which is empty when the offset is outside the snapshot or the resolver
	/// resolves no applicable location.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="locationsResolverAsync"/>, <paramref name="documentUri"/>, or <paramref name="snapshot"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="OperationCanceledException">The operation was canceled.</exception>
	/// <remarks>
	/// The request is the one of <see cref="ResolveAtOffsetAsync"/>. A location in this document whose position the snapshot cannot hold
	/// is left out, as <see cref="ResolveAtOffsetAsync"/> reports it as no navigation.
	/// </remarks>
	public static async Task<IReadOnlyList<DefinitionNavigationTarget>> ResolveManyAtOffsetAsync(
		Func<DefinitionRequest, CancellationToken, Task<IReadOnlyList<DefinitionLocation>>> locationsResolverAsync,
		DocumentUri documentUri,
		ITextSnapshot snapshot,
		int offset,
		IEqualityComparer<DocumentUri>? documentUriComparer = null,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(locationsResolverAsync);
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(snapshot);

		cancellationToken.ThrowIfCancellationRequested();

		if (!IsOffsetInSnapshot(snapshot, offset))
			return [];

		IReadOnlyList<DefinitionLocation> locations = await locationsResolverAsync(CreateOffsetRequest(documentUri, snapshot, offset), cancellationToken)
			.ConfigureAwait(false);

		return
		[
			.. locations
				.Select(location => CreateTarget(snapshot, location, requestDocumentUri: documentUri, documentUriComparer))
				.OfType<DefinitionNavigationTarget>(),
		];
	}

	// The request carries the identifier that contains the offset, or the one that ends at it, and the offset itself.
	private static DefinitionRequest CreateOffsetRequest(DocumentUri documentUri, ITextSnapshot snapshot, int offset)
	{
		string documentText = GetSnapshotText(snapshot);

		TextRange? name = IdentifierOperations.FindTokenSpan(
			snapshot,
			offset,
			policy: IdentifierCharacterPolicy.Default,
			mode: IdentifierSpanMode.Containing
		);

		return new DefinitionRequest(
			documentUri,
			documentText,
			symbolName: name is { } span ? documentText.Substring(span.Offset, span.Length) : string.Empty,
			symbolOffset: offset
		);
	}

	// A location names the requesting document either by no URI or by the request's own URI, which a language server returns for a
	// definition in the same file; the comparer of the host's identity policy decides whether two spellings are that document.
	internal static DefinitionNavigationTarget? CreateTarget(
		ITextSnapshot snapshot,
		DefinitionLocation? location,
		DocumentUri requestDocumentUri,
		IEqualityComparer<DocumentUri>? documentUriComparer
	)
	{
		if (location is null)
			return null;

		// A location in another document is the host's to open, so its coordinates are not validated
		// against a document they do not address.
		IEqualityComparer<DocumentUri> comparer = documentUriComparer ?? new DocumentIdentityPolicy().Comparer;

		if (location.DocumentUri is not null && !comparer.Equals(location.DocumentUri, requestDocumentUri))
			return new DefinitionNavigationTarget(location);

		TextPosition start = location.NavigationStart;

		// A negative line or character, or a line beyond the snapshot, cannot identify a location, so it is
		// rejected symmetrically with the offset bounds instead of being clamped.
		if (start.Line < 0 || start.Line >= snapshot.LineCount || start.Character < 0)
			return null;

		return new DefinitionNavigationTarget(location, start);
	}

	internal static bool IsOffsetInSnapshot(ITextSnapshot snapshot, int offset) => offset >= 0 && offset <= snapshot.TextLength;

	// The request contracts carry the snapshot text rather than the snapshot itself, so the text is
	// materialized once per resolution and shared by the hover probe and its definition request. A
	// string-backed snapshot returns its backing instance for the full range.
	internal static string GetSnapshotText(ITextSnapshot snapshot) => snapshot.GetText(0, snapshot.TextLength);
}
