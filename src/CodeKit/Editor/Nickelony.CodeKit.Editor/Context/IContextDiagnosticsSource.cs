using Nickelony.CodeKit.Editor.Notifications;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Context;

/// <summary>Gives <see cref="EditorContextService"/> the diagnostics the host shows for its open documents.</summary>
/// <remarks>
/// <see cref="IChangeNotificationSource.Changed"/> is raised when the diagnostics of any document changed,
/// and may be raised on any thread. <see cref="GetDiagnostics"/> runs on the dispatcher thread of the service,
/// during <see cref="EditorContextService.Capture"/>.
/// Members added after 1.0 arrive as default interface members, so a source that the host wrote keeps compiling.
/// </remarks>
public interface IContextDiagnosticsSource : IChangeNotificationSource
{
	/// <summary>Returns the diagnostics of a document, placed in the text the editor shows now.</summary>
	/// <param name="documentUri">The document to read.</param>
	/// <param name="lines">
	/// The line map of the text the editor shows now, so the source converts offsets to positions.
	/// </param>
	/// <returns>
	/// The diagnostics in document order, or an empty list when the source holds none for the document.
	/// </returns>
	IReadOnlyList<ContextDiagnostic> GetDiagnostics(DocumentUri documentUri, TextLineMap lines);
}
