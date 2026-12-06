using Nickelony.CodeKit.Editor.Notifications;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Context;

/// <summary>
/// Gives <see cref="EditorContextService"/> one document the host has open, which an editor shows or a store holds.
/// </summary>
/// <remarks>
/// Every member runs on the dispatcher thread of the service. <see cref="IChangeNotificationSource.Changed"/> is raised
/// when the caret, the selection, the text, the visible lines or a member of the document changed.
/// Members added after 1.0 arrive as default interface members, so an implementation keeps compiling.
/// </remarks>
public interface IEditorContextDocument : IChangeNotificationSource
{
	/// <summary>The URI the host opened the document with.</summary>
	DocumentUri DocumentUri { get; }

	/// <summary>The language of the document, or <see langword="null"/> when the host names none.</summary>
	string? LanguageId { get; }

	/// <summary>Whether the document is the one the user works in; at most one open document is.</summary>
	bool IsActive { get; }

	/// <summary>Whether the document has unsaved changes.</summary>
	/// <remarks>
	/// A document that does not track it reports <see langword="false"/>, which a snapshot shows as saved.
	/// </remarks>
	bool IsDirty { get; }

	/// <summary>Reads the text, the caret, the selection and the visible lines now.</summary>
	/// <returns>A copy of what the editor shows.</returns>
	EditorViewSnapshot CaptureView();
}
