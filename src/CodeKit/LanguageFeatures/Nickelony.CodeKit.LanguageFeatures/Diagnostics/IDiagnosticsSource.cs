using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Diagnostics;

/// <summary>
/// Produces the diagnostics of documents without a request: a source pushes them, and a consumer pulls
/// the current ones.
/// </summary>
/// <remarks>
/// <para>
/// A language server pushes diagnostics, and a local analyzer may produce them on its own schedule, so a source
/// announces each change with <see cref="DiagnosticsChanged"/> instead of answering a request. A producer that answers
/// a request for one snapshot implements <see cref="IDiagnosticsProvider"/>.
/// </para>
/// <para>
/// A consumer shows a set at its offsets in the text as it is now, without mapping it through the edits
/// made since the producer read the text. A source therefore raises a set only when it describes the text
/// that the host last reported, and it drops a set that a later edit superseded.
/// </para>
/// <para>
/// A set also names the version of the text the producer computed it for, which is the number
/// the host gave that text, when the producer knows it: <see cref="DiagnosticsChangedEventArgs.Version"/>
/// and <see cref="DiagnosticsSnapshot.Version"/> carry it. The text the host changed since is newer than the set,
/// so a host that tells an agent which text its diagnostics describe reports that version and not the one it holds now.
/// </para>
/// <para>
/// Members added after 1.0 arrive as default interface members, so a source that the host wrote keeps compiling.
/// </para>
/// </remarks>
public interface IDiagnosticsSource
{
	/// <summary>Raised when the source's current diagnostics for a document change.</summary>
	/// <remarks>
	/// <para>
	/// The diagnostics list is an owned immutable snapshot that remains valid after the callback returns.
	/// </para>
	/// <para>
	/// The event is raised on a thread of the source's choosing, so a handler marshals to the thread of its view
	/// and returns quickly, as <c>DiagnosticsSourceExtensions.Subscribe</c> does for a controller. A source that raises
	/// on a fixed thread, such as <c>ProjectDiagnosticsSource</c>, says so in its own documentation.
	/// <see cref="GetDiagnostics"/> may be called from any thread.
	/// </para>
	/// </remarks>
	event EventHandler<DiagnosticsChangedEventArgs>? DiagnosticsChanged;

	/// <summary>
	/// Returns the current diagnostics for a document with the version of the text they were computed for.
	/// </summary>
	/// <param name="documentUri">The URI of the document.</param>
	/// <returns>
	/// An owned immutable snapshot of the current diagnostics and their version, with an empty list when the source
	/// holds none for the document.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="documentUri"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The diagnostics and the version are one read, so they always belong together. A source whose producer numbers
	/// no text states a <see langword="null"/> version.
	/// </remarks>
	DiagnosticsSnapshot GetDiagnostics(DocumentUri documentUri);
}
