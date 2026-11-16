using Nickelony.CodeKit.Editor.Notifications;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Context;

/// <summary>
/// Gives <see cref="EditorContextService"/> one document the host has open, which an editor shows or a store holds.
/// </summary>
/// <remarks>
/// Every member runs on the dispatcher thread of the service. <see cref="IChangeNotificationSource.Changed"/> is raised
/// when the caret, the selection, the text, the visible lines or a member of the document changed.
/// </remarks>
public interface IEditorContextDocument : IChangeNotificationSource
{
	/// <summary>The URI the host opened the document with.</summary>
	DocumentUri DocumentUri { get; }

	/// <summary>The language of the document, or <see langword="null"/> when the host names none.</summary>
	string? LanguageId { get; }

	/// <summary>Whether the document is the one the person works in; at most one open document is.</summary>
	bool IsActive { get; }

	/// <summary>Whether the document has changes that are not saved to its file.</summary>
	bool IsDirty { get; }

	/// <summary>Reads the text, the caret, the selection and the visible lines now.</summary>
	/// <returns>A copy of what the editor shows.</returns>
	EditorViewSnapshot CaptureView();
}
