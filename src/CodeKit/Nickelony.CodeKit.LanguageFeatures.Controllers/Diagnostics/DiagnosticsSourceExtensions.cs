using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Diagnostics;

/// <summary>Subscribes an editor of one document to the diagnostics a source pushes.</summary>
public static class DiagnosticsSourceExtensions
{
	/// <summary>Delivers the current diagnostics of a document, then each change of them, to a callback on the UI thread.</summary>
	/// <param name="source">The source that pushes the diagnostics of every document it knows.</param>
	/// <param name="documentUri">The document whose diagnostics reach the callback.</param>
	/// <param name="dispatcher">The dispatcher of the thread that runs the callback.</param>
	/// <param name="onChanged">Receives each list of diagnostics, the first time with the diagnostics the source holds when the call returns.</param>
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
	/// The first delivery lets a second editor of an open document show the diagnostics the source already published. A language-server provider
	/// names each document by the URI the host opened it with, and the default comparer matches a path that differs only in case
	/// on a case-insensitive volume. A source whose current read throws keeps no handler, and the exception reaches the caller.
	/// </remarks>
	public static IDisposable Subscribe(
		this IDiagnosticsSource source,
		DocumentUri documentUri,
		IUiDispatcher dispatcher,
		Action<IReadOnlyList<Diagnostic>> onChanged,
		IEqualityComparer<DocumentUri>? documentUriComparer = null
	)
	{
		ArgumentNullException.ThrowIfNull(source);
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(dispatcher);
		ArgumentNullException.ThrowIfNull(onChanged);

		var subscription = new DocumentUpdateSubscription<IReadOnlyList<Diagnostic>>(
			documentUri,
			documentUriComparer: documentUriComparer ?? new DocumentIdentityPolicy().Comparer,
			dispatcher,
			onChanged
		);

		void Handler(object? _, DiagnosticsUpdatedEventArgs e) => subscription.HandleUpdated(e.DocumentUri, e.Diagnostics);

		source.DiagnosticsUpdated += Handler;

		try
		{
			subscription.Start(() => source.DiagnosticsUpdated -= Handler, source.GetDiagnostics(documentUri));
		}
		catch
		{
			// A source that fails to read its current diagnostics leaves no handler behind for a subscription the caller never received.
			source.DiagnosticsUpdated -= Handler;
			throw;
		}

		return subscription;
	}
}
