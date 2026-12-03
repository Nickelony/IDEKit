using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.SemanticTokens;

/// <summary>Subscribes an editor of one document to the semantic tokens a source pushes.</summary>
public static class SemanticTokensSourceExtensions
{
	/// <summary>
	/// Delivers the current semantic tokens of a document, then each change of them, to a callback on the UI thread.
	/// </summary>
	/// <param name="source">The source that pushes the semantic tokens of every document it knows.</param>
	/// <param name="documentUri">The document whose tokens reach the callback.</param>
	/// <param name="identityPolicy">
	/// The identity policy of the host, which decides whether the document URI of a source's update
	/// names <paramref name="documentUri"/>.
	/// </param>
	/// <param name="dispatcher">The dispatcher of the thread that runs the callback.</param>
	/// <param name="onChanged">
	/// Receives each list of tokens with the version
	/// of the text they were computed for, which is <see langword="null"/> for a text without a number, the first time
	/// with the tokens and the version the source holds when the call returns.
	/// </param>
	/// <returns>The subscription, which stops the deliveries when it is disposed on any thread.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="source"/>, <paramref name="documentUri"/>, <paramref name="identityPolicy"/>,
	/// <paramref name="dispatcher"/> or <paramref name="onChanged"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// The first delivery lets a second editor of an open document color the tokens the source already published.
	/// A language-server provider names each document by the URI the host opened it with, and the policy matches a path
	/// that differs only in case on a case-insensitive volume. A source whose current read throws keeps no handler,
	/// and the exception reaches the caller.
	/// </remarks>
	public static IDisposable Subscribe(
		this ISemanticTokensSource source,
		DocumentUri documentUri,
		DocumentIdentityPolicy identityPolicy,
		IUiDispatcher dispatcher,
		Action<IReadOnlyList<SemanticToken>, long?> onChanged
	)
	{
		ArgumentNullException.ThrowIfNull(source);
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(identityPolicy);
		ArgumentNullException.ThrowIfNull(dispatcher);
		ArgumentNullException.ThrowIfNull(onChanged);

		var subscription = new DocumentUpdateSubscription<(IReadOnlyList<SemanticToken> Tokens, long? Version)>(
			documentUri,
			documentUriComparer: identityPolicy.Comparer,
			dispatcher,
			onChanged: update => onChanged(update.Tokens, update.Version)
		);

		void Handler(object? _, SemanticTokensChangedEventArgs e) => subscription.HandleChanged(e.DocumentUri, (e.Tokens, e.Version));

		source.SemanticTokensChanged += Handler;

		try
		{
			SemanticTokensSnapshot current = source.GetSemanticTokens(documentUri);
			subscription.Start(() => source.SemanticTokensChanged -= Handler, (current.Tokens, current.Version));
		}
		catch
		{
			// A source that fails to read its current tokens leaves no handler behind for a subscription the caller never received.
			source.SemanticTokensChanged -= Handler;
			throw;
		}

		return subscription;
	}
}
