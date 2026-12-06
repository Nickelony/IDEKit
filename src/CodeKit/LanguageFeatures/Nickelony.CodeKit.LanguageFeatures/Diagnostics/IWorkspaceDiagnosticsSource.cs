using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Diagnostics;

/// <summary>
/// Produces the diagnostics of documents that the host has not opened, such as the files of a workspace
/// that a server analyzes.
/// </summary>
/// <remarks>
/// <para>
/// An <see cref="IDiagnosticsSource"/> reports the documents the host opened, with offsets into the text it holds.
/// This source reports the others, keyed by the URI the producer named, with a line and character for a problems list.
/// A document the host opens moves to <see cref="IDiagnosticsSource"/>, and this source announces an empty set for it.
/// </para>
/// <para>
/// A source that reports no such diagnostics does not implement the interface,
/// so a host that holds only an <see cref="IDiagnosticsSource"/> reads it with a type test,
/// for example <c>source as IWorkspaceDiagnosticsSource</c>.
/// </para>
/// <para>
/// Members added after 1.0 arrive as default interface members, so a source that the host wrote keeps compiling.
/// </para>
/// </remarks>
public interface IWorkspaceDiagnosticsSource
{
	/// <summary>Raised when the source's current diagnostics for an unopened document change.</summary>
	/// <remarks>
	/// The diagnostics list is an owned immutable snapshot that remains valid after the callback returns.
	/// An empty list means the source holds no diagnostic for the document. The event names the document by the key
	/// that <see cref="GetWorkspaceDiagnostics"/> lists it under, also for an empty list, so a host that keys its list
	/// by the URI text removes the row it added. The event is raised on a thread of the source's choosing, so a handler
	/// marshals to the thread of its view and returns quickly, and <see cref="GetWorkspaceDiagnostics"/> may be called
	/// from any thread.
	/// </remarks>
	event EventHandler<WorkspaceDiagnosticsChangedEventArgs>? WorkspaceDiagnosticsChanged;

	/// <summary>Returns the current diagnostics of every unopened document that has some.</summary>
	/// <returns>An owned immutable snapshot, keyed by document URI, that lists no document with an empty set.</returns>
	IReadOnlyDictionary<DocumentUri, IReadOnlyList<WorkspaceDiagnostic>> GetWorkspaceDiagnostics();
}
