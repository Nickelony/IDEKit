using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.SemanticTokens;

/// <summary>Subscribes an editor of one document to the semantic tokens a source pushes.</summary>
public static class SemanticTokensSourceExtensions
{
	/// <summary>Delivers the current semantic tokens of a document, then each change of them, to a callback on the UI thread.</summary>
	/// <param name="source">The source that pushes the semantic tokens of every document it knows.</param>
	/// <param name="documentUri">The document whose tokens reach the callback.</param>
	/// <param name="dispatcher">The dispatcher of the thread that runs the callback.</param>
	/// <param name="onChanged">Receives each list of tokens, the first time with the tokens the source holds when the call returns.</param>
	/// <param name="documentUriComparer">
	/// Compares the document URIs of the source's updates with <paramref name="documentUri"/>, or <see langword="null"/> to use the comparer
	/// of the default <see cref="DocumentIdentityPolicy"/>.
	/// </param>
	/// <returns>The subscription, which stops the deliveries when it is disposed on any thread.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="source"/>, <paramref name="documentUri"/>, <paramref name="dispatcher"/> or <paramref name="onChanged"/>
	/// is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// The first delivery lets a second editor of an open document color the tokens the source already published. A language-server provider
	/// names each document by the URI the host opened it with, and the default comparer matches a path that differs only in case
	/// on a case-insensitive volume. A source whose current read throws keeps no handler, and the exception reaches the caller.
	/// </remarks>
	public static IDisposable Subscribe(
		this ISemanticTokensSource source,
		DocumentUri documentUri,
		IUiDispatcher dispatcher,
		Action<IReadOnlyList<SemanticToken>> onChanged,
		IEqualityComparer<DocumentUri>? documentUriComparer = null
	)
	{
		ArgumentNullException.ThrowIfNull(source);
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(dispatcher);
		ArgumentNullException.ThrowIfNull(onChanged);

		var subscription = new DocumentUpdateSubscription<SemanticToken>(
			documentUri,
			documentUriComparer: documentUriComparer ?? new DocumentIdentityPolicy().Comparer,
			dispatcher,
			onChanged
		);

		void Handler(object? _, SemanticTokensUpdatedEventArgs e) => subscription.HandleUpdated(e.DocumentUri, e.SemanticTokens);

		source.SemanticTokensUpdated += Handler;

		try
		{
			subscription.Start(() => source.SemanticTokensUpdated -= Handler, source.GetSemanticTokens(documentUri));
		}
		catch
		{
			// A source that fails to read its current tokens leaves no handler behind for a subscription the caller never received.
			source.SemanticTokensUpdated -= Handler;
			throw;
		}

		return subscription;
	}
}
