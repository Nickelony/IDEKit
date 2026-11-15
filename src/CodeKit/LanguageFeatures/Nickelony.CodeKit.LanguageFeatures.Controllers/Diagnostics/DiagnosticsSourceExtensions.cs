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
	/// <param name="identity">
	/// The identity policy of the host, which decides whether the document URI of a source's update names <paramref name="documentUri"/>.
	/// </param>
	/// <param name="dispatcher">The dispatcher of the thread that runs the callback.</param>
	/// <param name="onChanged">Receives each list of diagnostics, the first time with the diagnostics the source holds when the call returns.</param>
	/// <returns>The subscription, which stops the deliveries when it is disposed on any thread.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="source"/>, <paramref name="documentUri"/>, <paramref name="identity"/>,
	/// <paramref name="dispatcher"/> or <paramref name="onChanged"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// The first delivery lets a second editor of an open document show the diagnostics the source already published. A language-server provider
	/// names each document by the URI the host opened it with, and the policy matches a path that differs only in case on a case-insensitive volume.
	/// A source whose current read throws keeps no handler, and the exception reaches the caller.
	/// </remarks>
	public static IDisposable Subscribe(
		this IDiagnosticsSource source,
		DocumentUri documentUri,
		DocumentIdentityPolicy identity,
		IUiDispatcher dispatcher,
		Action<IReadOnlyList<Diagnostic>> onChanged
	)
	{
		ArgumentNullException.ThrowIfNull(onChanged);
		return Subscribe(source, documentUri, identity, dispatcher, onChanged: (diagnostics, _) => onChanged(diagnostics));
	}

	/// <summary>
	/// Delivers the current diagnostics of a document with the version of the text they were computed for, then each change of them, to a callback
	/// on the UI thread.
	/// </summary>
	/// <param name="source">The source that pushes the diagnostics of every document it knows.</param>
	/// <param name="documentUri">The document whose diagnostics reach the callback.</param>
	/// <param name="identity">
	/// The identity policy of the host, which decides whether the document URI of a source's update names <paramref name="documentUri"/>.
	/// </param>
	/// <param name="dispatcher">The dispatcher of the thread that runs the callback.</param>
	/// <param name="onChanged">
	/// Receives each list of diagnostics with the version of the text they were computed for, which is <see langword="null"/> for a text
	/// without a number, the first time with the diagnostics and the version the source holds when the call returns.
	/// </param>
	/// <returns>The subscription, which stops the deliveries when it is disposed on any thread.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="source"/>, <paramref name="documentUri"/>, <paramref name="identity"/>,
	/// <paramref name="dispatcher"/> or <paramref name="onChanged"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// The first delivery reads <see cref="IDiagnosticsSource.GetDiagnosticsSnapshot"/>, so a second editor of an open document shows the diagnostics
	/// the source already published under the version it computed them for. A language-server provider names each document by the URI the host
	/// opened it with, and the policy matches a path that differs only in case on a case-insensitive volume. A source whose current read throws
	/// keeps no handler, and the exception reaches the caller.
	/// </remarks>
	public static IDisposable Subscribe(
		this IDiagnosticsSource source,
		DocumentUri documentUri,
		DocumentIdentityPolicy identity,
		IUiDispatcher dispatcher,
		Action<IReadOnlyList<Diagnostic>, long?> onChanged
	)
	{
		ArgumentNullException.ThrowIfNull(source);
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(identity);
		ArgumentNullException.ThrowIfNull(dispatcher);
		ArgumentNullException.ThrowIfNull(onChanged);

		var subscription = new DocumentUpdateSubscription<(IReadOnlyList<Diagnostic> Diagnostics, long? Version)>(
			documentUri,
			documentUriComparer: identity.Comparer,
			dispatcher,
			onChanged: update => onChanged(update.Diagnostics, update.Version)
		);

		void Handler(object? _, DiagnosticsUpdatedEventArgs e) => subscription.HandleUpdated(e.DocumentUri, (e.Diagnostics, e.Version));

		source.DiagnosticsUpdated += Handler;

		try
		{
			DiagnosticsSnapshot current = source.GetDiagnosticsSnapshot(documentUri);
			subscription.Start(() => source.DiagnosticsUpdated -= Handler, (current.Diagnostics, current.Version));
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