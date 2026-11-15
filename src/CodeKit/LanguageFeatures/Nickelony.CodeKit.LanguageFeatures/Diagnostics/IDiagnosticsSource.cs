using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Diagnostics;

/// <summary>Produces the diagnostics of documents without a request: a source pushes them, and a consumer pulls the current ones.</summary>
/// <remarks>
/// <para>
/// A language server pushes diagnostics, and a local analyzer may produce them on its own schedule, so a source
/// announces each change with <see cref="DiagnosticsUpdated"/> instead of answering a request. A producer that answers a request for one snapshot
/// implements <see cref="IDiagnosticsProvider"/>.
/// </para>
/// <para>
/// A consumer shows a set at its offsets in the text as it is now, without mapping it through the edits made since the producer read the text.
/// A source therefore raises a set only when it describes the text that the host last reported, and it drops a set that a later edit superseded.
/// </para>
/// <para>
/// A set also names the version of the text the producer computed it for, which is the number the host gave that text, when the producer knows it:
/// <see cref="DiagnosticsUpdatedEventArgs.Version"/> and <see cref="DiagnosticsSnapshot.Version"/> carry it. The text the host changed since is newer
/// than the set, so a host that tells an agent which text its diagnostics describe reports that version and not the one it holds now.
/// </para>
/// </remarks>
public interface IDiagnosticsSource
{
	/// <summary>Raised when the source's current diagnostics for a document change.</summary>
	/// <remarks>
	/// The diagnostics list is an owned immutable snapshot that remains valid after the callback returns.
	/// </remarks>
	event EventHandler<DiagnosticsUpdatedEventArgs>? DiagnosticsUpdated;

	/// <summary>Returns the current diagnostics for a document.</summary>
	/// <param name="documentUri">The URI of the document.</param>
	/// <returns>An owned immutable snapshot of the current diagnostics, or an empty list when the source holds none for the document.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="documentUri"/> is <see langword="null"/>.</exception>
	IReadOnlyList<Diagnostic> GetDiagnostics(DocumentUri documentUri);

	/// <summary>Returns the current diagnostics for a document with the version of the text they were computed for.</summary>
	/// <param name="documentUri">The URI of the document.</param>
	/// <returns>
	/// An owned immutable snapshot of the current diagnostics and their version, with an empty list when the source holds none for the document.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="documentUri"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The diagnostics and the version are one read, so they always belong together. The default implementation reads <see cref="GetDiagnostics"/>
	/// and states no version, which is right for a source whose producer numbers no text.
	/// </remarks>
	DiagnosticsSnapshot GetDiagnosticsSnapshot(DocumentUri documentUri) => new(GetDiagnostics(documentUri), version: null);
}
